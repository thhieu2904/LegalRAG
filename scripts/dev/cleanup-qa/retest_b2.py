"""Run the B2 scenarios against the local, synthetic cleanup QA project."""

import argparse
import json
import os
import subprocess
import sys
import time
from datetime import datetime, timedelta
from pathlib import Path
from uuid import uuid4

from playwright.sync_api import expect, sync_playwright

import browser
import cleanup_agent_sim as simulator
from browser import button, objects, report, shot
from probe import admin_headers, health, save_form
from seed import DOCX_MIME, database, docx_fixture, fixture_id, pdf_fixture, request, upload
from browser_web import (ACCENTED, EXTERNAL, FORMS, NORMAL, QA_DIR, VN, admin, catchup_ui,
                         change_form_schedule, chat_ui, find_form, forms_ui, outage_ui,
                         schedule_rows, schedule_ui, view, wait_for)


def compose(*args, capture=False):
    return subprocess.run(['docker', '--context', 'desktop-linux', 'compose', '-p',
                           'legalrag-cleanup-qa', '-f', str(QA_DIR / 'compose.yml'), *args],
                          check=True, text=True, errors='replace', capture_output=capture)


def start_only(service):
    container_id = compose('ps', '-a', '-q', service, capture=True).stdout.strip()
    assert len(container_id) == 64 and all(c in '0123456789abcdef' for c in container_id), (service, container_id)
    subprocess.run(['docker', '--context', 'desktop-linux', 'container', 'start', container_id], check=True)


def admin_ok(path, method='GET', data=None, expected=200):
    status, result = admin(path, method, data)
    assert status == expected, (path, status, result)
    return result


def disable_forms():
    settings = admin_ok('/settings/forms')
    admin_ok('/settings/forms', 'PUT', {**settings, 'enabled': False})


def minio_snapshot(prefix):
    code = ("import json, os, sys; from minio import Minio; "
            "c=Minio(os.environ['MINIO_ENDPOINT'], os.environ['MINIO_ACCESS_KEY'], "
            "os.environ['MINIO_SECRET_KEY'], secure=False); b=os.environ['MINIO_BUCKET']; "
            "print(json.dumps([c.get_bucket_versioning(b).status, "
            "sorted(o.object_name for o in c.list_objects(b,prefix=sys.argv[1],recursive=True))]))")
    result = compose('run', '--rm', '--no-deps', '--pull', 'never', 'storage-service',
                     'python', '-B', '-c', code, prefix, capture=True)
    versioning, keys = json.loads(result.stdout)
    return versioning, set(keys)


def startup(page):
    compose('stop', 'admin-service', 'postgres')
    since = datetime.now(VN).isoformat(timespec='seconds')
    start_only('admin-service')
    def schema_error():
        logs = compose('logs', '--no-color', '--since', since, 'admin-service', capture=True)
        return next((line for line in logs.stdout.splitlines() if 'schema initialization failed' in line), None)
    failure = wait_for(schema_error, 25)
    before = compose('ps', '-q', 'admin-service', capture=True).stdout.strip()
    started = time.monotonic()
    start_only('postgres')
    wait_for(lambda: admin('/settings')[0] == 200, 25)
    view(page)
    expect(page.get_by_role('region', name=FORMS).locator('tbody tr').first).to_be_visible(timeout=5000)
    elapsed = time.monotonic() - started
    after = compose('ps', '-q', 'admin-service', capture=True).stdout.strip()
    assert elapsed <= 30 and before == after, (elapsed, before, after)
    logs = compose('logs', '--no-color', '--since', since, 'admin-service', capture=True)
    assert logs.stdout.count('Started server process') == 1, logs.stdout
    shot(page, 'b2-01-postgres')
    return {'schema_error': failure, 'recovered_seconds': round(elapsed, 2), 'admin_container': after}


def chat_section(page):
    page.get_by_text('Tùy chọn thêm', exact=True).click()
    return page.locator('details').filter(has=page.get_by_role('heading', name='Lịch sử chat')).first


def storage_late(page):
    initial = objects('user_forms')
    neighbors = {prefix: objects(prefix) for prefix in ('documents', 'forms')}
    assert initial
    slot = datetime.now(VN).replace(second=0, microsecond=0) + timedelta(minutes=2)
    change_form_schedule(page, slot)
    run_id = None
    try:
        compose('stop', 'admin-service', 'storage-service')
        time.sleep(max(0, (slot - datetime.now(VN)).total_seconds()) + 2)
        start_only('admin-service')
        def pending_run():
            rows = schedule_rows(slot)
            return rows[0][0] if len(rows) == 1 and rows[0][1] == 'pending' else None
        run_id = str(wait_for(pending_run, 30))
        with database() as db:
            first_retry = db.execute('SELECT created_at FROM cleanup_runs WHERE id=%s', (run_id,)).fetchone()[0]
        time.sleep(9)
        with database() as db:
            last_retry = db.execute('SELECT created_at FROM cleanup_runs WHERE id=%s', (run_id,)).fetchone()[0]
            logs = db.execute('SELECT status,path,reason FROM cleanup_log WHERE run_id=%s', (run_id,)).fetchall()
        assert (last_retry - first_retry).total_seconds() >= 4 and len(logs) == 1 and logs[0][1] is None, logs
        assert logs[0][2] and 'kho' in logs[0][2].lower(), logs
        # List objects directly from the QA MinIO container while storage stays stopped.
        versioning, keys = minio_snapshot('user_forms/')
        assert keys == initial, sorted(initial ^ keys)
        view(page)
        form_logs = page.get_by_role('region', name=FORMS).locator('details')
        form_logs.locator('summary').click()
        expect(form_logs.get_by_text(logs[0][2], exact=True)).to_have_count(1)
        section = chat_section(page)
        button(section, 'Xóa ngay').click()
        chat_result = section.get_by_text('Đã xóa', exact=False)
        expect(chat_result).to_be_visible(timeout=25000)
        chat_notice = chat_result.inner_text()
        with database() as db:
            assert db.execute('SELECT count(*) FROM cleanup_log WHERE run_id=%s', (run_id,)).fetchone()[0] == 1
        shot(page, 'b2-02-storage-wait-chat', full_page=True)
    except Exception:
        start_only('storage-service')
        start_only('admin-service')
        wait_for(lambda: admin('/settings')[0] == 200, 30)
        disable_forms()
        raise
    start_only('storage-service')
    try:
        def done():
            rows = schedule_rows(slot)
            return rows if len(rows) == 1 and rows[0][1] == 'done' else None
        result = wait_for(done, 50)
        assert str(result[0][0]) == run_id and result[0][2] == {'deleted': len(initial), 'error': 0}, result
        assert not objects('user_forms') and all(objects(prefix) == keys for prefix, keys in neighbors.items())
        time.sleep(5)
        assert schedule_rows(slot) == result
        view(page)
        expect(page.get_by_role('region', name=FORMS).get_by_text('Chưa có biểu mẫu.')).to_be_visible()
        shot(page, 'b2-02-storage-recovered', full_page=True)
        return {'scheduled': slot.isoformat(), 'run': run_id, 'wait_log': logs[0][2],
                'retry_span_seconds': (last_retry - first_retry).total_seconds(),
                'chat_while_storage_off': chat_notice, 'minio_count_during_outage': len(initial),
                'minio_versioning': versioning, 'summary': result[0][2]}
    finally:
        disable_forms()


def manual_outage(page):
    before = objects('user_forms')
    outage_ui(page)
    time.sleep(7)
    assert objects('user_forms') == before and any(ACCENTED in key for key in before)
    return {'unchanged_after_storage_returns': len(before)}


def settings_for(directory):
    settings = admin_ok('/settings/external')
    return admin_ok('/settings/external', 'PUT', {**settings, 'enabled': False,
                    'directory': directory, 'include_subdirectories': True})['settings']


def poll(agent, settings):
    status, response = simulator.api('/poll', {'agent_id': agent, 'validation': {
        'version': settings['version'], 'state': 'valid', 'file_count': 3}})
    assert status == 200, (status, response)
    return response['run']


def queue_external():
    return admin_ok('/run/external', 'POST', expected=202)['id']


def payload(agent, paths):
    return {'agent_id': agent, 'complete': True, 'entries': [
        {'id': str(uuid4()), 'path': path, 'status': 'deleted'} for path in paths]}


def send(run_id, body, expected=200):
    status, reply = simulator.api(f'/runs/{run_id}/results', body)
    assert status == expected, (status, reply)
    return reply


def run_state(run_id):
    return admin_ok(f'/runs/{run_id}')


def external_names(_page):
    settings = settings_for(r'D:\MayQuet')
    agent = str(uuid4())
    run_id = queue_external()
    assert poll(agent, settings)['id'] == run_id
    outside = [r'D:\Another\a.pdf', r'D:\MayQuet\..\a.pdf', r'D:\MayQuet2\a.pdf']
    for item in outside:
        send(run_id, payload(agent, [item]), 422)
    good = [r'D:\MayQuet\scan~1.pdf', r'D:\MayQuet\aux.pdf', r'D:\MayQuet\docker\a.pdf']
    assert len(send(run_id, payload(agent, good))['accepted']) == 3
    assert run_state(run_id)['status'] == 'done'
    next_id = queue_external()
    assert poll(agent, settings)['id'] == next_id
    send(next_id, payload(agent, []))
    return {'accepted': good, 'rejected_422': outside, 'run': run_id, 'next_run': next_id}


def replacement_agent(_page):
    settings = settings_for(r'D:\MayQuet')
    a, b = str(uuid4()), str(uuid4())
    run_id = queue_external()
    assert poll(a, settings)['id'] == run_id
    waiting = queue_external()
    assert poll(b, settings) is None and run_state(run_id)['status'] == 'running'
    with database() as db:
        assert db.execute("UPDATE cleanup_agent SET last_seen=now()-interval '11 minutes' WHERE agent_id=%s", (a,)).rowcount == 1
    assert poll(b, settings)['id'] == waiting
    assert run_state(run_id)['status'] == 'interrupted'
    body = payload(a, [r'D:\MayQuet\late.pdf'])
    reply = send(run_id, body)
    assert reply['complete'] and send(run_id, body) == reply
    with database() as db:
        logs = db.execute('SELECT path,status FROM cleanup_log WHERE run_id=%s ORDER BY created_at', (run_id,)).fetchall()
    assert logs == [(None, 'interrupted'), (r'D:\MayQuet\late.pdf', 'deleted')], logs
    send(waiting, payload(b, []))
    return {'original_run': run_id, 'waiting_run': waiting, 'audit': logs}


def changed_directory(page):
    agent = str(uuid4())
    old = settings_for(r'D:\MayQuet')
    old_id = queue_external()
    assert poll(agent, old)['id'] == old_id
    view(page)
    section = page.get_by_role('region', name=EXTERNAL)
    section.get_by_label('Đường dẫn trên máy HCC').fill(r'D:\MayQuetMoi')
    with page.expect_response(lambda res: res.request.method == 'PUT' and '/cleanup/settings/external' in res.url) as save:
        button(section, 'Kiểm tra và lưu').click()
    assert save.value.status == 200
    new = save.value.json()['settings']
    assert poll(agent, new) is None and run_state(old_id)['status'] == 'interrupted'
    with page.expect_response(lambda res: res.request.method == 'POST' and '/cleanup/run/external' in res.url) as clicked:
        button(section, 'Xóa ngay').click()
    assert clicked.value.status == 202
    run_id = clicked.value.json()['id']
    claimed = poll(agent, new)
    assert claimed['id'] == run_id and claimed['directory'] == r'D:\MayQuetMoi'
    send(run_id, payload(agent, [r'D:\MayQuetMoi\scan.pdf']))
    assert run_state(run_id)['status'] == 'done'
    return {'interrupted': old_id, 'new_run': run_id, 'old_version': old['version'], 'new_version': new['version']}


def blocked_paths(page):
    view(page)
    section = page.get_by_role('region', name=EXTERNAL)
    initial = admin_ok('/settings/external')['version']
    paths = [r'C:\Users\QA\OneDrive', r'C:\Users\QA\OneDrive\Documents',
             r'C:\Users\QA\OneDrive - ABC\Desktop', r'C:\Windows.old\x',
             r'C:\$Recycle.Bin', r'C:\System Volume Information', r'C:\Users\QA\OneDrive\Documents\Scan']
    for index, path in enumerate(paths):
        section.get_by_label('Đường dẫn trên máy HCC').fill(path)
        with page.expect_response(lambda res: res.request.method == 'PUT' and '/cleanup/settings/external' in res.url) as save:
            button(section, 'Kiểm tra và lưu').click()
        if index == len(paths) - 1:
            assert save.value.status == 200 and save.value.json()['onedrive']
            expect(section.get_by_text('Bản trên cloud OneDrive cũng có thể bị xóa.')).to_be_visible()
        else:
            assert save.value.status == 422 and admin_ok('/settings/external')['version'] == initial, path
            expect(section.get_by_role('alert')).to_be_visible()
        shot(page, f'b2-07-path-{index + 1}', full_page=True)
    return {'blocked_422': paths[:-1], 'allowed_with_warning': paths[-1]}


def dots(page):
    key = upload('user_forms/qa-b2', 'Don..docx', docx_fixture('QA dấu chấm', 1), DOCX_MIME)
    view(page)
    section = page.get_by_role('region', name=FORMS)
    find_form(section, 'Don..docx').get_by_role('button', name='Xóa', exact=True).click()
    expect(section.get_by_text('Đã xóa 1 tệp.')).to_be_visible(timeout=25000)
    assert key not in objects('user_forms')
    return {'deleted': key}


def delete_record(route, record):
    status, _, raw = request(19001, f'/admin/{route}/{record}', 'DELETE', headers=admin_headers())
    assert status == 200, (status, raw.decode())
    return json.loads(raw)


def document_objects(page):
    before = {prefix: objects(prefix) for prefix in ('documents', 'forms', 'user_forms')}
    browser.documents(page)
    assert objects('documents') == before['documents'] - {'documents/qa-van-ban-03.pdf'}
    assert objects('forms') == before['forms'] and objects('user_forms') == before['user_forms']
    browser.templates(page)
    assert objects('forms') == before['forms'] and objects('user_forms') == before['user_forms']

    linked_doc = fixture_id('document-2')
    with database() as db:
        linked_pdf, linked_word = db.execute('''SELECT d.file_path,f.template_path FROM documents d
            JOIN forms f ON f.document_id=d.id WHERE d.id=%s''', (linked_doc,)).fetchone()
    assert linked_pdf in objects('documents') and linked_word in objects('forms')
    delete_record('documents', linked_doc)
    with database() as db:
        assert db.execute('SELECT count(*) FROM forms WHERE document_id=%s', (linked_doc,)).fetchone()[0] == 0
    assert linked_pdf not in objects('documents')
    word_remains = linked_word in objects('forms')

    shared = []
    for route, prefix, extension in [('documents', 'documents', 'pdf'), ('forms', 'forms', 'docx')]:
        sample = f'qa-b2-shared-{uuid4().hex}.{extension}'
        baseline = objects(prefix)
        key = upload(prefix, sample, pdf_fixture(3) if route == 'documents' else docx_fixture('QA dùng chung'),
                     'application/pdf' if route == 'documents' else DOCX_MIME)
        first, second = uuid4(), uuid4()
        with database() as db:
            if route == 'documents':
                owner = db.execute('SELECT collection_id FROM documents WHERE id=%s', (fixture_id('document-1'),)).fetchone()[0]
                for record in (first, second):
                    db.execute('INSERT INTO documents(id,collection_id,title,filename,file_path) VALUES(%s,%s,%s,%s,%s)',
                               (record, owner, 'QA B2 dùng chung', sample, key))
            else:
                for record in (first, second):
                    db.execute('INSERT INTO forms(id,document_id,form_name,template_path) VALUES(%s,%s,%s,%s)',
                               (record, fixture_id('document-1'), 'QA B2 dùng chung', key))
        first_result = delete_record(route, first)
        assert objects(prefix) == baseline | {key}, first_result
        second_result = delete_record(route, second)
        assert objects(prefix) == baseline, second_result
        shared.append({'key': key, 'first_delete': first_result, 'second_delete': second_result})
    return {'linked_word_remains': word_remains, 'linked_word': linked_word, 'shared': shared}


def verify_geometry(page):
    form_section = page.get_by_role('region', name=FORMS)
    expect(form_section.locator('tbody tr').first).to_be_visible()
    shot(page, 'b02-layout', full_page=True)
    measures = []
    for width, height in [(1440, 1000), (1024, 800)]:
        page.set_viewport_size({'width': width, 'height': height})
        dimensions = page.evaluate('''() => {
          const controls = [...document.querySelectorAll('form label input[type=checkbox]')];
          return {width: innerWidth, scroll: document.documentElement.scrollWidth,
            times: [...document.querySelectorAll('input[type=time]')].map(el => el.getBoundingClientRect().width),
            checkboxes: controls.map(box => {
              const text = document.createRange(); text.selectNodeContents(box.nextSibling);
              const a=box.getBoundingClientRect(), b=text.getBoundingClientRect();
              return {box: a.width, textX: b.x, boxRight: a.right, centerDelta: Math.abs(a.y+a.height/2-b.y-b.height/2)};
            })};
        }''')
        shot(page, f'b2-10-layout-{width}', full_page=True)
        find_form(form_section, NORMAL).get_by_role('button', name='Xem').click()
        dialog = page.get_by_role('dialog')
        expect(dialog.frame_locator('iframe').locator('body')).to_contain_text('QA phiếu đã điền 01')
        bounds = dialog.bounding_box()
        center = [bounds['x'] + bounds['width'] / 2, bounds['y'] + bounds['height'] / 2]
        shot(page, f'b2-10-preview-{width}')
        button(dialog, 'Đóng').click()
        form_section.get_by_role('searchbox').fill('')
        measures.append({**dimensions, 'dialog_center': center, 'expected_center': [width / 2, height / 2]})
    page.set_viewport_size({'width': 1440, 'height': 1000})
    return measures


def external_status(page):
    with database() as db:
        db.execute("UPDATE cleanup_agent SET last_seen=now()-interval '11 minutes'")
    settings_for(str(simulator.VIRTUAL_DIRECTORY))
    view(page)
    section = page.get_by_role('region', name=EXTERNAL)
    with page.expect_response(lambda res: res.request.method == 'POST' and '/cleanup/run/external' in res.url) as queued:
        button(section, 'Xóa ngay').click()
    assert queued.value.status == 202
    run_id = queued.value.json()['id']
    expect(section.get_by_text('Sẽ chạy khi mở app')).to_be_visible()
    shot(page, 'b2-10-external-pending', full_page=True)
    for key in (None, '', 'qa-invalid'):
        assert simulator.api('/poll', {'agent_id': str(uuid4())}, key=key)[0] == 401
    assert request(19001, '/admin/cleanup/settings', headers={'X-Cleanup-Agent-Key': simulator.KEY})[0] == 401
    simulator.STATE = simulator.RUNTIME / f'b2-agent-{uuid4().hex}.json'
    marker = page.evaluate('() => window.qaB2NavigationMarker = Date.now()')
    simulator.run(hold=True, repeat=False)
    with database() as db:
        assert db.execute('SELECT count(*) FROM cleanup_log WHERE run_id=%s', (run_id,)).fetchone()[0] == 0
    simulator.run(hold=False, repeat=True)
    expect(section.get_by_text('Đã xóa 3 tệp, bỏ qua 5, lỗi 0.')).to_be_visible(timeout=20000)
    assert page.evaluate('() => window.qaB2NavigationMarker') == marker
    with database() as db:
        logs = db.execute('SELECT status,path FROM cleanup_log WHERE run_id=%s ORDER BY created_at DESC', (run_id,)).fetchall()
    assert len(logs) == 9 and len({p for _, p in logs if p}) == 8 and logs[0] == ('done', None), logs
    section.locator('summary').click()
    expect(section.get_by_text('ordinary.txt', exact=False).first).to_be_visible()
    shot(page, 'b2-10-external-complete', full_page=True)
    return {'run': run_id, 'no_reload': True, 'logs': logs}


def layout(page):
    view(page)
    measures = verify_geometry(page)
    report('b2-10-geometry', sizes=measures)
    details = external_status(page)
    report('b09-agent', status='PASS', **details)
    for value in measures:
        assert value['scroll'] == value['width'], value
        assert value['times'] and all(width <= 140 for width in value['times']), value
        assert len(value['checkboxes']) >= 2 and all(box['textX'] >= box['boxRight'] and box['centerDelta'] <= 5
                                                     for box in value['checkboxes']), value
        assert all(abs(a - b) <= 2 for a, b in zip(value['dialog_center'], value['expected_center'])), value
    return details


def audit_order(page):
    blocks = {}
    view(page)
    chat = chat_section(page)
    for block, locator in [('forms', page.get_by_role('region', name=FORMS)),
                           ('external', page.get_by_role('region', name=EXTERNAL)), ('chat', chat)]:
        items = admin_ok(f'/logs?block={block}')['items']
        first = items[0]
        rows = [item for item in items if item['run_id'] == first['run_id']]
        assert first['path'] is None and first['count'] is None and first['status'] == 'done', (block, first)
        assert len(rows) >= 2 and any(row['path'] for row in rows[1:]), (block, rows)
        log = locator.locator('details').first if block != 'chat' else locator.locator('details').last
        log.locator('summary').click()
        ui_rows = log.locator('tbody tr')
        expect(ui_rows.first.get_by_text('Hoàn tất', exact=True)).to_be_visible()
        expect(ui_rows.nth(1)).to_contain_text(rows[1]['path'])
        shot(page, f'b2-11-audit-{block}', full_page=True)
        blocks[block] = {'first': first['status'], 'next_path': rows[1]['path'], 'run': first['run_id']}
    return blocks


def interrupted_audit(page):
    replacement = replacement_agent(page)
    items = admin_ok('/logs?block=external')['items']
    rows = [item for item in items if item['run_id'] == replacement['original_run']]
    assert len(rows) == 2, rows
    view(page)
    log = page.get_by_role('region', name=EXTERNAL).locator('details')
    log.locator('summary').click()
    expect(log.get_by_text(r'D:\MayQuet\late.pdf', exact=True).first).to_be_visible()
    shot(page, 'b2-11-audit-external-interrupted', full_page=True)
    order = [item['status'] for item in rows]
    assert order == ['interrupted', 'deleted'], {'run': replacement['original_run'], 'actual_top_first': order}
    return {'run': replacement['original_run'], 'actual_top_first': order}


def baseline_services(_page):
    health()
    version, entries = minio_snapshot('user_forms/')
    assert version == 'Off', version
    return {'versioning': version, 'user_forms': len(entries)}


def form_save(_page):
    save_form()
    key = 'user_forms/qa-api-save/qa-direct-save.docx'
    with database() as db:
        count = db.execute('SELECT count(*) FROM form_submissions WHERE output_file_path=%s', (key,)).fetchone()[0]
    assert count == 1 and key in objects('user_forms'), count
    return {'submissions': count, 'key': key}


def run_clock(page):
    try:
        return schedule_ui(page)
    finally:
        disable_forms()


def run_catchup(page):
    try:
        return catchup_ui(page)
    finally:
        disable_forms()


def main():
    cases = {'b2-01': startup, 'b2-02': storage_late, 'b2-03': manual_outage, 'b2-04': external_names,
             'b2-05': replacement_agent, 'b2-06': changed_directory, 'b2-07': blocked_paths,
             'b2-08': dots, 'b2-09': document_objects, 'b2-10': layout, 'b2-11': audit_order,
             'b2-11-interrupted': interrupted_audit, 'b03-b05': forms_ui, 'b06-clock': run_clock,
             'b06-catchup': run_catchup, 'b10-chat': chat_ui, 'a01-a09': baseline_services, 'a12': form_save}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cases', nargs='+', choices=cases)
    args = parser.parse_args()
    browser.REPORT = browser.REPORT.with_name('cleanup-qa-b2')
    tmp = browser.RUNTIME / 'b2-browser-temp'
    tmp.mkdir(parents=True, exist_ok=True)
    os.environ.update(TMP=str(tmp), TEMP=str(tmp), TMPDIR=str(tmp), DOCKER_CONTEXT='desktop-linux',
                      COMPOSE_DISABLE_ENV_FILE='1')
    chrome = Path(r'C:\Program Files\Google\Chrome\Application\chrome.exe')
    with sync_playwright() as playwright:
        context = playwright.chromium.launch_persistent_context(
            browser.RUNTIME / 'b2-browser-profile', executable_path=chrome, headless=True,
            viewport={'width': 1440, 'height': 1000}, timezone_id='Asia/Ho_Chi_Minh', locale='vi-VN',
            args=['--disable-background-networking', '--no-default-browser-check', '--no-first-run'])
        try:
            context.route('**/*', browser.local_only)
            page = context.pages[0]
            page.set_default_timeout(12000)
            page.on('dialog', lambda dialog: dialog.dismiss())
            browser.goto(page, '/admin/login')
            page.evaluate('localStorage.clear()')
            browser.login(page)
            for case in args.cases:
                browser.run_case(page, case, cases[case])
        finally:
            context.close()
    if browser.CASES:
        sys.exit(1)


if __name__ == '__main__':
    main()
