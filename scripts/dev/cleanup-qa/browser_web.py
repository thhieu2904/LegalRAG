"""Browser and integration checks for the LegalRAG web cleanup QA stack."""

import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import time
from datetime import datetime, timedelta, timezone
from uuid import uuid4

from playwright.sync_api import expect, sync_playwright

import browser
from browser import BASE, button, goto, local_only, objects, report, shot
from cleanup_agent_sim import VIRTUAL_DIRECTORY, api as agent_api
from probe import admin_headers, api
from seed import database, docx_fixture, request, upload, DOCX_MIME


QA_DIR = Path(__file__).resolve().parent
VN = timezone(timedelta(hours=7))
FORMS = 'Form trong hệ thống'
EXTERNAL = 'Thư mục bên ngoài'
NORMAL = '000000000001_qa-phieu-01.docx'
ACCENTED = 'Phiếu thử có dấu.docx'
CORRUPT = 'qa-phieu-44.docx'
TEXT = 'qa-phieu-45.txt'


def compose(*args):
    result = subprocess.run(['docker', 'compose', '--project-name', 'legalrag-cleanup-qa', '--file',
                             str(QA_DIR / 'compose.yml'), *args], text=True,
                            env={**os.environ, 'COMPOSE_DISABLE_ENV_FILE': '1'}, check=True)
    return result


def admin(path, method='GET', data=None):
    status, _, raw = request(19001, '/admin/cleanup' + path, method, json.dumps(data).encode() if data is not None else None,
                             headers={**admin_headers(), 'Content-Type': 'application/json'})
    return status, json.loads(raw)


def wait_for(check, seconds=20):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        result = check()
        if result:
            return result
        time.sleep(0.6)
    raise AssertionError(f'Condition did not arrive within {seconds} seconds')


def view(page):
    goto(page, '/admin/cleanup')
    expect(page.get_by_role('heading', name='Dọn dữ liệu')).to_be_visible()
    expect(page.get_by_role('region', name=FORMS)).to_be_visible()


def find_form(section, name):
    section.get_by_role('searchbox').fill(name)
    row = section.get_by_role('row').filter(has_text=name)
    expect(row).to_have_count(1)
    return row


def forms_ui(page):
    goto(page, '/admin/user-forms')
    page.wait_for_url(BASE + '/admin/cleanup')
    expect(page.get_by_role('link', name='Dọn dữ liệu')).to_be_visible()
    expect(page.get_by_role('link', name='Biểu mẫu đã điền')).to_have_count(0)
    expect(page.get_by_role('heading', name='Lịch sử chat')).not_to_be_visible()
    shot(page, 'b01-menu-redirect')
    section = page.get_by_role('region', name=FORMS)
    expect(section.get_by_text('Trang 1/3 · 45 mục')).to_be_visible()
    expect(section.locator('tbody tr')).to_have_count(20)
    shot(page, 'b02-layout', full_page=True)
    assert 'CCCD' not in section.locator('thead').inner_text()
    for column in ('Tên tệp', 'Phiên', 'Dung lượng', 'Ngày tạo'):
        sort = section.get_by_role('button', name=column)
        sort.click()
        expect(sort.locator('..')).to_have_attribute('aria-sort', 'ascending')
        sort.click()
        expect(sort.locator('..')).to_have_attribute('aria-sort', 'descending')
    section.get_by_role('button', name='Trang sau').click()
    expect(section.get_by_text('Trang 2/3 · 45 mục')).to_be_visible()
    section.get_by_role('checkbox', name='Chọn cả trang').check()
    expect(section.get_by_role('button', name='Xóa đã chọn (20)')).to_be_enabled()
    shot(page, 'b03-paginate-select')
    section.get_by_role('checkbox', name='Chọn cả trang').uncheck()
    row = find_form(section, 'qa-phieu-43.docx')
    expect(row.get_by_text('—', exact=True)).to_be_visible()

    for index, (name, body) in enumerate([(NORMAL, 'QA phiếu đã điền 01'), (ACCENTED, 'QA phiếu đã điền 06'),
                                         (TEXT, None), (CORRUPT, None)], 1):
        find_form(section, name).get_by_role('button', name='Xem').click()
        dialog = page.get_by_role('dialog')
        if body:
            expect(dialog.locator('iframe')).to_have_attribute('sandbox', '')
            expect(dialog.frame_locator('iframe').locator('body')).to_contain_text(body)
        else:
            expect(dialog.get_by_text('Không xem trước được.')).to_be_visible()
        shot(page, f'b04-preview-{index}')
        button(dialog, 'Đóng').click()

    before = {prefix: objects(prefix) for prefix in ('documents', 'forms', 'user_forms')}
    find_form(section, NORMAL).get_by_role('button', name='Xóa', exact=True).click()
    expect(section.get_by_text('Đã xóa 1 tệp.')).to_be_visible(timeout=25000)
    section.get_by_role('searchbox').fill('qa-phieu-4')
    section.get_by_role('checkbox', name=f'Chọn {CORRUPT}', exact=True).check()
    section.get_by_role('checkbox', name=f'Chọn {TEXT}', exact=True).check()
    button(section, 'Xóa đã chọn (2)').click()
    expect(section.get_by_text('Đã xóa 2 tệp.')).to_be_visible(timeout=25000)
    expect(section.get_by_role('row').filter(has_text=CORRUPT)).to_have_count(0)
    shot(page, 'b05-deleted')
    after = {prefix: objects(prefix) for prefix in before}
    removed = before['user_forms'] - after['user_forms']
    assert {Path(key).name for key in removed} == {NORMAL, CORRUPT, TEXT}
    assert before['documents'] == after['documents'] and before['forms'] == after['forms']
    for invalid in ['documents/qa-van-ban-01.pdf', 'forms/something.docx', 'user_forms/a/../outside.docx']:
        assert admin('/forms/delete', 'POST', {'keys': [invalid]})[0] == 422
    report('b05-storage-boundary', before={key: len(value) for key, value in before.items()},
           after={key: len(value) for key, value in after.items()}, removed=sorted(removed))

    return narrow_ui(page)


def narrow_ui(page):
    view(page)
    section = page.get_by_role('region', name=FORMS)
    page.set_viewport_size({'width': 1024, 'height': 800})
    expect(section.get_by_text('Trang 1/', exact=False)).to_be_visible()
    dimensions = page.evaluate('''() => ({page:document.documentElement.scrollWidth, viewport:innerWidth,
        overflow:[...document.querySelectorAll('main table')].some(table=>table.scrollWidth>table.parentElement.clientWidth)})''')
    assert dimensions['page'] == dimensions['viewport'] == 1024 and not dimensions['overflow'], dimensions
    shot(page, 'b14-viewport-1024')
    page.set_viewport_size({'width': 1440, 'height': 1000})
    return {'viewports': dimensions}


def outage_ui(page):
    view(page)
    section = page.get_by_role('region', name=FORMS)
    row = find_form(section, ACCENTED)
    compose('stop', 'storage-service')
    try:
        row.get_by_role('button', name='Xóa', exact=True).click()
        expect(section.get_by_text('Lượt xóa có lỗi. Xem chi tiết trong nhật ký.')).to_be_visible(timeout=40000)
        section.locator('summary').click()
        expect(section.get_by_text('Kho biểu mẫu không xác nhận đã xóa tệp.')).to_be_visible()
        shot(page, 'b07-failed-delete-log', full_page=True)
        view(page)
        expect(section.get_by_text('Không kết nối được kho biểu mẫu. Hãy thử lại.')).to_be_visible()
        expect(section.get_by_text('Chưa có biểu mẫu.')).to_have_count(0)
        assert admin('/forms')[0] == 502
        shot(page, 'b07-storage-unavailable', full_page=True)
    finally:
        compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'storage-service')
    assert any(ACCENTED in key for key in objects('user_forms'))


def external_ui(page):
    view(page)
    section = page.get_by_role('region', name=EXTERNAL)
    path = section.get_by_label('Đường dẫn trên máy HCC')
    invalid = [r'\\qa\share', 'D:\\', r'D:\Scanner\..\Files', r'C:\Windows\Temp', r'C:\Program Files\Test',
               r'C:\Program Files (x86)\Test', r'C:\ProgramData\Test', r'C:\Users\QA\AppData\Local',
               r'D:\LegalRAG', r'D:\LegalRAG-source', r'D:\LegalRAG-Desktop', r'D:\QA\Docker\Data',
               r'D:\QA\.ssh', r'D:\QA\.git', r'C:\Users', r'C:\Users\QA', r'C:\Users\QA\Desktop',
               r'C:\Users\QA\Documents', r'C:\Users\QA\Downloads', r'C:\Users\QA\Pictures',
               r'C:\Users\QA\Videos', r'C:\Users\QA\Music']
    initial = admin('/settings/external')[1]['version']
    for index, value in enumerate(invalid, 1):
        path.fill(value)
        with page.expect_response(lambda res: '/cleanup/settings/external' in res.url and res.request.method == 'PUT') as change:
            button(section, 'Kiểm tra và lưu').click()
        assert change.value.status == 422, value
        expect(section.get_by_role('alert')).to_be_visible()
        if index in (1, 2, 3, 4, 9, 12, 13, 15, 18):
            shot(page, f'b08-blocked-{index}', full_page=True)
    assert admin('/settings/external')[1]['version'] == initial
    path.fill(r'C:\Users\QA\OneDrive - QA\Scans')
    button(section, 'Kiểm tra và lưu').click()
    expect(section.get_by_text('Bản trên cloud OneDrive cũng có thể bị xóa.')).to_be_visible()
    shot(page, 'b08-onedrive', full_page=True)
    path.fill(str(VIRTUAL_DIRECTORY))
    section.get_by_role('checkbox', name='Gồm thư mục con').check()
    button(section, 'Kiểm tra và lưu').click()
    expect(section.get_by_text('Đang chờ app kiểm tra')).to_be_visible()
    assert admin('/settings/external')[1]['directory'] == str(VIRTUAL_DIRECTORY)
    shot(page, 'b08-documents-valid', full_page=True)

    button(section, 'Xóa ngay').click()
    expect(section.get_by_text('Sẽ chạy khi mở app')).to_be_visible()
    shot(page, 'b09-agent-offline', full_page=True)
    for value in (None, '', 'qa-invalid'):
        assert agent_api('/poll', {'agent_id': str(uuid4())}, key=value)[0] == 401
    assert request(19001, '/admin/cleanup/settings', headers={'X-Cleanup-Agent-Key': 'qa-agent-local-only'})[0] == 401

    for args in [['--hold-results'], ['--repeat-results']]:
        subprocess.run([sys.executable, '-B', str(QA_DIR / 'cleanup_agent_sim.py'), *args], check=True)
    expect(section.get_by_text('App đang kết nối')).to_be_visible(timeout=15000)
    expect(section.get_by_text('Hợp lệ, có', exact=False)).to_be_visible()
    section.locator('summary').click()
    expect(section.get_by_text('ordinary.txt', exact=False)).to_be_visible()
    for text in ['Tệp đang mở.', 'Tệp tạo hoặc sửa dưới 10 phút.', 'Symlink hoặc junction.', 'Tệp hệ thống.']:
        expect(section.get_by_text(text, exact=True).first).to_be_visible()
    logs = admin('/logs?block=external')[1]
    paths = [row['path'] for row in logs['items'] if row['path']]
    assert logs['total'] == 9 and len(set(paths)) == len(paths) == 8, logs['total']
    shot(page, 'b09-agent-audit', full_page=True)
    return {'blocked': len(invalid), 'agent_log_rows': logs['total']}


def chat_ui(page):
    # The browser reruns may take several minutes. Refresh the two designated fixture timestamps before checking the cutoff.
    with database() as db:
        db.execute("UPDATE query_sessions SET last_accessed = (now() AT TIME ZONE 'UTC') - interval '2 minutes' "
                   "WHERE user_identifier = 'cleanup-qa-seed' AND right(session_id,4) IN ('0041','0042')")
    view(page)
    page.get_by_text('Tùy chọn thêm', exact=True).click()
    section = page.locator('details').filter(has=page.get_by_role('heading', name='Lịch sử chat')).first
    expect(section.get_by_text('8 phiên · 30 câu hỏi')).to_be_visible()
    button(section, 'Xóa ngay').click()
    expect(section.get_by_text('Đã xóa 6 phiên và 22 câu hỏi.')).to_be_visible(timeout=20000)
    expect(section.get_by_text('2 phiên · 8 câu hỏi')).to_be_visible()
    section.get_by_text('Nhật ký', exact=True).click()
    expect(section.get_by_text('4 câu hỏi', exact=True).first).to_be_visible()
    shot(page, 'b10-chat-after', full_page=True)
    logs = admin('/logs?block=chat')[1]
    assert 'Câu hỏi QA giả' not in json.dumps(logs, ensure_ascii=False)
    with database() as db:
        active_ids = db.execute('SELECT session_id FROM query_sessions ORDER BY 1').fetchall()
        assert [row[0][-4:] for row in active_ids] == ['0041', '0042']
        mark = db.execute("SELECT highest FROM cleanup_session_mark WHERE day = to_char(now() AT TIME ZONE 'UTC','YYYYMMDD')").fetchone()[0]
        assert mark == 50
        assert db.execute("SELECT count(*) FROM query_logs WHERE query_text LIKE 'Câu hỏi QA giả %%'").fetchone()[0] == 8
        db.execute("DELETE FROM query_logs WHERE query_text LIKE 'Câu hỏi QA giả %%'")
    compose('restart', 'query-service')
    compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'query-service')
    status, result = api(19002, '/session/start', {})
    assigned = result['session_info']['session_id']
    assert status == 200 and int(assigned[-4:]) > mark
    goto(page, '/admin')
    expect(page.get_by_text('Tổng truy vấn', exact=True).locator('..')).to_contain_text('0')
    expect(page.get_by_text('Trạng thái Microservices')).to_be_visible()
    shot(page, 'b10-dashboard-empty', full_page=True)
    return {'active': active_ids, 'marked': mark, 'assigned_after_restart': assigned, 'logs_after_manual_clear': 0}


def change_form_schedule(page, future, past=None):
    view(page)
    section = page.get_by_role('region', name=FORMS)
    form = section.get_by_role('form', name='Lịch forms')
    expect(form).to_be_visible()
    remove_times = form.get_by_role('button', name='Bỏ giờ', exact=False)
    for _ in range(remove_times.count()):
        remove_times.first.click()
    form.get_by_role('checkbox').check()
    for slot in [value for value in (past, future) if value]:
        form.get_by_label('Giờ dọn mới').fill(slot.strftime('%H:%M'))
        button(form, 'Thêm giờ').click()
    with page.expect_response(lambda res: '/cleanup/settings/forms' in res.url and res.request.method == 'PUT') as saved:
        button(form, 'Lưu lịch').click()
    assert saved.value.status == 200


def schedule_rows(slot):
    with database() as db:
        return db.execute("SELECT id, status, summary FROM cleanup_runs WHERE block='forms' AND scheduled_at=%s", (slot,)).fetchall()


def finished(slot):
    rows = schedule_rows(slot)
    return rows if len(rows) == 1 and rows[0][1] == 'done' else None


def schedule_logs(page):
    view(page)
    section = page.get_by_role('region', name=FORMS)
    expect(section.get_by_text('Chưa có biểu mẫu.')).to_be_visible()
    logs = section.locator('details')
    logs.locator('summary').click()
    expect(logs.get_by_text('Tự động', exact=True).first).to_be_visible()
    expect(logs.get_by_role('button', name='Trang sau')).to_be_enabled()
    shot(page, 'b06-schedule-complete', full_page=True)
    logs.get_by_role('button', name='Trang sau').click()
    expect(logs.get_by_text('Trang 2/', exact=False)).to_be_visible()
    shot(page, 'b11-log-page-2', full_page=True)


def schedule_ui(page):
    base = datetime.now(VN).replace(second=0, microsecond=0)
    future, past = base + timedelta(minutes=2), base - timedelta(minutes=1)
    prior_past_runs = schedule_rows(past)
    initial = objects('user_forms')
    side = {prefix: objects(prefix) for prefix in ('documents', 'forms')}
    assert initial
    change_form_schedule(page, future, past)
    shot(page, 'b06-schedule-configured', full_page=True)
    compose('restart', 'admin-service')
    compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'admin-service')
    assert objects('user_forms') == initial and schedule_rows(past) == prior_past_runs

    first = wait_for(lambda: finished(future), seconds=max(35, int((future - datetime.now(VN)).total_seconds()) + 40))
    assert first[0][2]['deleted'] == len(initial) and not objects('user_forms')
    compose('restart', 'admin-service')
    compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'admin-service')
    assert finished(future) == first and schedule_rows(past) == prior_past_runs
    assert all(objects(prefix) == keys for prefix, keys in side.items())
    report('b06-clock', scheduled=future.isoformat(), ignored=past.isoformat(), first_summary=first[0][2])
    schedule_logs(page)
    return {'first_deleted': len(initial)}


def catchup_ui(page):
    schedule_logs(page)
    side = {prefix: objects(prefix) for prefix in ('documents', 'forms')}
    upload('user_forms/qa-schedule', 'catchup.docx', docx_fixture('QA catch-up sample', 1), DOCX_MIME)
    base = datetime.now(VN).replace(second=0, microsecond=0)
    catchup, past = base + timedelta(minutes=2), base - timedelta(minutes=8)
    prior_past_runs = schedule_rows(past)
    change_form_schedule(page, catchup, past)
    compose('stop', 'admin-service')
    while datetime.now(VN) <= catchup + timedelta(seconds=1):
        time.sleep(0.7)
    assert len(objects('user_forms')) == 1
    compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'admin-service')
    recovered = wait_for(lambda: finished(catchup))
    assert recovered[0][2]['deleted'] == 1 and not objects('user_forms')
    compose('restart', 'admin-service')
    compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'admin-service')
    assert finished(catchup) == recovered
    assert schedule_rows(past) == prior_past_runs and all(objects(prefix) == keys for prefix, keys in side.items())
    report('b06-catchup', recovered=catchup.isoformat(), ignored=past.isoformat(), recovered_summary=recovered[0][2])
    settings = admin('/settings/forms')[1]
    assert admin('/settings/forms', 'PUT', {**settings, 'enabled': False})[0] == 200
    return {'caught_up': 1}


def main():
    cases = {'forms': forms_ui, 'narrow': narrow_ui, 'outage': outage_ui, 'external': external_ui,
             'chat': chat_ui, 'schedule': schedule_ui, 'catchup': catchup_ui}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cases', nargs='+', choices=cases)
    args = parser.parse_args()
    browser.REPORT = browser.REPORT.with_name('cleanup-qa-web')
    runtime_tmp = browser.RUNTIME / 'web-browser-temp'
    runtime_tmp.mkdir(parents=True, exist_ok=True)
    os.environ.update({'TMP': str(runtime_tmp), 'TEMP': str(runtime_tmp), 'TMPDIR': str(runtime_tmp)})
    executable = Path(r'C:\Program Files\Google\Chrome\Application\chrome.exe')
    with sync_playwright() as playwright:
        context = playwright.chromium.launch_persistent_context(browser.RUNTIME / 'web-browser-profile',
            executable_path=executable, headless=True, viewport={'width': 1440, 'height': 1000},
            timezone_id='Asia/Ho_Chi_Minh', locale='vi-VN', args=['--disable-background-networking'])
        try:
            context.route('**/*', local_only)
            page = context.pages[0]
            page.set_default_timeout(12000)
            notifications = []
            def on_dialog(dialog):
                notifications.append(dialog.type)
                dialog.dismiss()
            page.on('dialog', on_dialog)
            goto(page, '/admin/login')
            page.locator('#username').fill('qa-admin')
            page.locator('#password').fill('qa-admin-baseline-only')
            button(page, 'Login').click()
            page.wait_for_url(BASE + '/admin')
            for name in args.cases:
                browser.run_case(page, 'web-' + name, cases[name])
            assert not notifications, notifications
        finally:
            context.close()
    if browser.CASES:
        raise SystemExit(1)


if __name__ == '__main__':
    main()
