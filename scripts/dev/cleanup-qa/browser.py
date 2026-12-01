"""Exercise the cleanup QA baseline in an installed Chrome or Edge."""

import argparse
import json
import os
import traceback
from pathlib import Path
from urllib.parse import urlencode, urlsplit

from docx import Document
from playwright.sync_api import TimeoutError as PlaywrightTimeout, expect, sync_playwright
from PyPDF2 import PdfReader

from seed import database, fixture_id, request


QA_DIR = Path(__file__).resolve().parent
RUNTIME = QA_DIR / '.runtime'
REPORT = QA_DIR.parents[2] / 'docs/operations.local/cleanup-qa-baseline'
BASE = 'http://127.0.0.1:3106'
ORIGINS = {f'127.0.0.1:{port}' for port in [3106, 19001, 19002, 19010, 19015]}
CASES = []


def report(name, **data):
    print(json.dumps({'case': name, **data}, ensure_ascii=False), flush=True)


def shot(page, name, full_page=False):
    page.screenshot(path=REPORT / f'{name}.png', full_page=full_page)


def goto(page, path):
    page.goto(BASE + path, wait_until='domcontentloaded')


def button(page, name):
    return page.get_by_role('button', name=name, exact=True)


def download(page, control, name):
    with page.expect_download(timeout=12000) as observed:
        control.click()
    result = observed.value
    path = RUNTIME / 'downloads' / name
    path.parent.mkdir(exist_ok=True)
    result.save_as(path)
    return result.suggested_filename, path


def word_text(path):
    return '\n'.join(paragraph.text for paragraph in Document(path).paragraphs)


def objects(prefix):
    status, _, raw = request(19010, '/list?' + urlencode({'prefix': prefix + '/'}))
    assert status == 200
    return {entry['name'] for entry in json.loads(raw)['files']}


def run_case(page, name, function):
    try:
        details = function(page) or {}
        report(name, status='PASS', **details)
    except Exception as error:
        CASES.append(name)
        report(name, status='FAIL', detail=str(error))
        traceback.print_exc()
        shot(page, name + '-fail')


def login(page):
    goto(page, '/admin/login')
    page.locator('#username').fill('qa-admin')
    page.locator('#password').fill('qa-wrong-baseline-password')
    with page.expect_response(lambda res: res.url.endswith('/auth/login')) as rejected:
        button(page, 'Login').click()
    assert rejected.value.status == 401
    rejection_label = page.get_by_text('Invalid username or password', exact=True)
    try:
        rejection_label.wait_for(timeout=2000)
        feedback = True
    except PlaywrightTimeout:
        feedback = False
    assert page.url == BASE + '/admin/login'
    assert page.evaluate("!localStorage.getItem('admin_token')")
    shot(page, '02-login-rejected')
    page.locator('#username').fill('qa-admin')
    page.locator('#password').fill('qa-admin-baseline-only')
    with page.expect_response(lambda res: res.url.endswith('/auth/login')) as accepted:
        button(page, 'Login').click()
    assert accepted.value.status == 200
    page.wait_for_url(BASE + '/admin')
    expect(page.get_by_role('heading', name='Tổng quan hệ thống')).to_be_visible()
    with database() as db:
        count = db.execute('SELECT count(*) FROM admin_users').fetchone()[0]
    protected = request(19001, '/admin/collections')[0]
    services = request(19001, '/admin/services-health')[0]
    shot(page, '02-login-accepted')
    assert count == 0 and protected == 401
    return {'wrong_password': 401, 'rejection_message_visible': feedback, 'login': 200, 'admin_users': count,
            'collections_without_token': protected, 'services_health_without_token': services}


def dashboard(page):
    goto(page, '/admin')
    metric = page.get_by_text('Tổng truy vấn', exact=True).locator('..')
    expect(metric).to_contain_text('30', timeout=15000)
    expected = {'Admin': 'healthy', 'Query': 'healthy', 'Storage': 'healthy', 'Form': 'healthy',
                'Embedding': 'down', 'Vector': 'down', 'Rerank': 'down', 'LLM': 'down'}
    for service, status in expected.items():
        name = page.get_by_text(f'{service} Service', exact=True)
        expect(name.locator('../..')).to_contain_text(status)
    shot(page, '03-dashboard', full_page=True)
    return {'metric': metric.inner_text(), 'services': expected}


def card(page, heading):
    return page.get_by_role('heading', name=heading, exact=True).locator('../..')


def collections(page):
    goto(page, '/admin/collections')
    expect(card(page, 'QA Bộ thủ tục 01')).to_be_visible()
    expect(card(page, 'QA Bộ thủ tục 02')).to_be_visible()
    button(page, 'Tạo bộ sưu tập mới').click()
    name = 'QA Bộ tạo để xóa'
    updated = 'QA Bộ đã sửa để xóa'
    page.locator('#display_name').fill(name)
    page.locator('#name').fill('qa-tao-sua-xoa')
    button(page, 'Tạo bộ sưu tập').click()
    expect(card(page, name)).to_be_visible()
    shot(page, '04-collection-created')
    card(page, name).get_by_role('button', name='Edit collection').click()
    page.locator('#display_name').fill(updated)
    page.locator('button[type=submit]').click()
    expect(card(page, updated)).to_be_visible()
    shot(page, '04-collection-edited')
    card(page, updated).get_by_role('button', name='Delete collection').click()
    page.locator('#confirm-text').fill(updated)
    button(page, 'Xóa vĩnh viễn').click()
    expect(card(page, updated)).to_have_count(0)
    shot(page, '04-collection-deleted')


def documents(page):
    key = 'documents/qa-van-ban-03.pdf'
    goto(page, '/admin/documents')
    for index in range(1, 4):
        expect(card(page, f'QA Văn bản {index:02}')).to_be_visible()
    shot(page, '05-documents-list')
    card(page, 'QA Văn bản 03').get_by_role('heading').click()
    global_list_stays = page.url == BASE + '/admin/documents'
    shot(page, '05-global-list-after-click')
    goto(page, '/admin/collections')
    card(page, 'QA Bộ thủ tục 01').get_by_role('heading').click()
    card(page, 'QA Văn bản 03').get_by_role('heading').click()
    expect(page.get_by_role('heading', level=1, name='QA Văn bản 03')).to_be_visible()
    shot(page, '05-document-details')
    filename, path = download(page, button(page, 'Tải xuống tài liệu'), 'admin-pdf.pdf')
    assert 'Fake PDF 3' in PdfReader(path).pages[0].extract_text()
    button(page, 'Quay lại danh sách tài liệu').click()
    card(page, 'QA Văn bản 03').get_by_title('Xóa', exact=True).click()
    with page.expect_response(lambda res: res.request.method == 'DELETE' and '/admin/documents/' in res.url) as deletion:
        button(page, 'Delete Permanently').click()
    expect(card(page, 'QA Văn bản 03')).to_have_count(0)
    on_disk = key in objects('documents')
    report('05-document-delete', http=deletion.value.status, response=deletion.value.json(), object_present=on_disk,
           opened_via_collection=True, global_list_stays_after_click=global_list_stays, valid_pdf=filename)
    shot(page, '05-document-deleted-in-ui')
    assert not on_disk, f'{filename} tải và mở PDF được, nhưng PDF vẫn còn trong MinIO sau khi xóa ở UI'


def templates(page):
    goto(page, f'/admin/documents/{fixture_id("document-1")}')
    expect(card(page, 'QA Mẫu Word 01')).to_be_visible()
    _, template = download(page, card(page, 'QA Mẫu Word 01').get_by_title('Tải xuống'), 'qa-upload.docx')
    assert 'QA Mẫu Word 01' in word_text(template)
    existing = objects('forms')
    button(page, 'Upload có sẵn').click()
    page.locator('#file-upload').set_input_files(template)
    name = 'QA Mẫu Word upload để xóa'
    page.locator('#form-name').fill(name)
    button(page, 'Tải lên').click()
    expect(card(page, name)).to_be_visible()
    added = objects('forms') - existing
    assert len(added) == 1
    shot(page, '06-template-uploaded')
    _, downloaded = download(page, card(page, name).get_by_title('Tải xuống'), 'admin-template-download.docx')
    assert downloaded.read_bytes() == template.read_bytes()
    assert 'QA Mẫu Word 01' in word_text(downloaded)
    card(page, name).get_by_title('Xóa', exact=True).click()
    with page.expect_response(lambda res: res.request.method == 'DELETE' and '/admin/forms/' in res.url) as deletion:
        button(page, 'Xóa biểu mẫu').click()
    expect(card(page, name)).to_have_count(0)
    remaining = objects('forms')
    report('06-template-delete', http=deletion.value.status, response=deletion.value.json(),
           object_present=bool(added & remaining))
    shot(page, '06-template-deleted-in-ui')
    assert remaining == existing, 'Mẫu đã xóa trên UI còn trong MinIO hoặc có thay đổi ngoài mẫu thử'


def user_forms(page):
    goto(page, '/admin/user-forms')
    expect(page.get_by_text('Tổng số biểu mẫu', exact=True).locator('..')).to_contain_text('44')
    expect(page.locator('tbody tr')).to_have_count(44)
    expect(page.get_by_text('Có CCCD', exact=True).locator('..')).to_contain_text('5')
    shot(page, '07-filled-forms-list')
    before = {prefix: objects(prefix) for prefix in ['documents', 'forms', 'user_forms']}
    assert len(before['user_forms']) == 45

    search = page.get_by_placeholder('Tìm kiếm theo tên file, session, CCCD...')
    checks = []
    for i, (search_text, expected_text) in enumerate([('000000000001', 'QA phiếu đã điền 01'),
                                                       ('Phiếu thử có dấu', 'QA phiếu đã điền 06')], 1):
        search.fill(search_text)
        expect(page.locator('tbody tr')).to_have_count(1)
        shot(page, f'07-filled-form-search-{i}')
        try:
            with page.expect_response(lambda res: '/download/' in res.url) as response:
                filename, path = download(page, page.get_by_title('Tải xuống', exact=True), f'admin-filled-{i}.docx')
            assert expected_text in word_text(path)
            checks.append({'search': search_text, 'filename': filename, 'valid_word': True,
                           'http': response.value.status, 'mime': response.value.headers.get('content-type')})
        except Exception as error:
            checks.append({'search': search_text, 'valid_word': False, 'detail': str(error)})
        shot(page, f'07-filled-form-download-{i}')

    search.fill('000000000001')
    page.get_by_title('Xóa', exact=True).click()
    shot(page, '07-filled-form-confirm-delete')
    page.get_by_text('Xóa', exact=True).click()
    expect(page.get_by_text('Không tìm thấy kết quả', exact=True)).to_be_visible()
    after = {prefix: objects(prefix) for prefix in before}
    removed = sorted(before['user_forms'] - after['user_forms'])
    unchanged = all(before[prefix] == after[prefix] for prefix in ('documents', 'forms'))
    removed_expected = removed == ['user_forms/qa-session-01/000000000001_qa-phieu-01.docx']
    report('08-minio-prefix-isolation', status='PASS' if removed_expected and unchanged else 'FAIL', removed=removed,
           before={prefix: len(keys) for prefix, keys in before.items()},
           after={prefix: len(keys) for prefix, keys in after.items()}, unchanged=unchanged)
    search.fill('')
    expect(page.locator('tbody tr')).to_have_count(43)
    shot(page, '07-filled-form-deleted')
    report('07-filled-form-downloads', downloads=checks, displayed=44, seeded=45)
    assert all(check['valid_word'] for check in checks), 'Ít nhất một tệp tải về không mở được bằng trình đọc Word'


def citizens(page):
    before = objects('user_forms')
    goto(page, '/chat')
    expect(page.locator('textarea').first).to_be_visible(timeout=15000)
    shot(page, '10-citizen-chat')
    goto(page, f'/forms/{fixture_id("document-1")}/qa-mau-word-01.docx')
    button(page, 'Điền qa name').click()
    page.get_by_role('dialog').locator('textarea').fill('Người dùng thử QA')
    button(page, 'Xong').click()
    shot(page, '10-citizen-form')
    filename, path = download(page, button(page, 'Tải Word'), 'citizen-export.docx')
    assert 'Người dùng thử QA' in word_text(path)
    after = objects('user_forms')
    assert before == after
    shot(page, '10-citizen-word-export')
    return {'filename': filename, 'valid_word': True, 'user_forms_before': len(before), 'user_forms_after': len(after)}


def local_only(route):
    url = urlsplit(route.request.url)
    if url.scheme in {'data', 'blob', 'about'} or (url.scheme == 'http' and url.netloc in ORIGINS):
        route.continue_()
    else:
        route.abort()


def main():
    global REPORT
    cases = {'03-dashboard': dashboard, '04-collections': collections, '05-documents': documents,
             '06-templates': templates, '07-filled-forms': user_forms, '10-citizens': citizens}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--smoke-shell', action='store_true', help='Check the two frontend shells with no backend')
    parser.add_argument('--case', choices=cases, action='append', help='Run only the selected cases after login')
    parser.add_argument('--web-report', action='store_true', help='Write rerun evidence beside the web QA report')
    args = parser.parse_args()
    if args.web_report:
        REPORT = REPORT.with_name('cleanup-qa-web')
    REPORT.mkdir(exist_ok=True)
    runtime_tmp = RUNTIME / 'browser-temp'
    runtime_tmp.mkdir(parents=True, exist_ok=True)
    os.environ.update({'TMP': str(runtime_tmp), 'TEMP': str(runtime_tmp), 'TMPDIR': str(runtime_tmp)})
    chrome = Path(r'C:\Program Files\Google\Chrome\Application\chrome.exe')
    edge = Path(r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe')
    executable = chrome if chrome.is_file() else edge
    with sync_playwright() as playwright:
        context = playwright.chromium.launch_persistent_context(
            RUNTIME / 'browser-profile', executable_path=executable, headless=True, accept_downloads=True,
            viewport={'width': 1440, 'height': 1000}, timezone_id='Asia/Ho_Chi_Minh', locale='vi-VN',
            args=['--disable-background-networking', '--no-default-browser-check', '--no-first-run'],
        )
        try:
            context.route('**/*', local_only)
            page = context.pages[0]
            page.set_default_timeout(12000)
            page.on('dialog', lambda dialog: dialog.dismiss())
            page.on('response', lambda res: report('browser-http', method=res.request.method, url=res.url, http=res.status)
                    if urlsplit(res.url).port in {19001, 19002, 19010, 19015} and res.request.method != 'OPTIONS' else None)
            page.goto(BASE + '/admin/login', wait_until='domcontentloaded')
            page.evaluate('localStorage.clear()')
            if args.smoke_shell:
                expect(page.get_by_role('heading', name='Admin Login')).to_be_visible()
                shot(page, '02-login-shell-only')
                goto(page, '/chat')
                expect(page.locator('textarea').first).to_be_visible()
                shot(page, '10-chat-shell-only')
                report('frontend-shells', status='PASS', routes=['/admin/login', '/chat'])
                return
            run_case(page, '02-login', login)
            for name in args.case or cases:
                run_case(page, name, cases[name])
        finally:
            context.close()
    if CASES:
        raise SystemExit(1)


if __name__ == '__main__':
    main()
