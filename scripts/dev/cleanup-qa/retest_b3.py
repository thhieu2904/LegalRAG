"""Run the B3 log-ordering, summary-count, pagination, and header checks against legalrag-cleanup-qa."""

import argparse
import json
import os
import subprocess
import sys
import time
from pathlib import Path
from uuid import uuid4

from playwright.sync_api import expect, sync_playwright

import browser
import retest_b2
from browser import BASE, button, goto, report, shot
from browser_web import EXTERNAL, FORMS, QA_DIR, view
from retest_b2 import (admin_ok, audit_order, chat_section, interrupted_audit, layout,
                       payload, poll, queue_external, run_state, send, settings_for, storage_late)
from seed import database


WAIT_TEXT = 'Chưa kết nối được kho biểu mẫu. Sẽ tự thử lại.'
ORPHAN_TEXT = 'Truy vấn không gắn phiên.'


def open_external_logs(page):
    view(page)
    section = page.get_by_role('region', name=EXTERNAL)
    details = section.locator('details').first
    details.locator('summary').click()
    expect(details.locator('tbody tr').first).to_be_visible()
    return details


def row_cells(row):
    return [cell.inner_text().strip() for cell in row.locator('td').all()]


def late_no_newer(page):
    settings = settings_for(r'D:\MayQuet')
    a, b = str(uuid4()), str(uuid4())
    run_a = queue_external()
    assert poll(a, settings)['id'] == run_a
    with database() as db:
        assert db.execute("UPDATE cleanup_agent SET last_seen=now()-interval '11 minutes' WHERE agent_id=%s",
                          (a,)).rowcount == 1
    assert poll(b, settings) is None
    assert run_state(run_a)['status'] == 'interrupted'
    late_path = r'D:\MayQuet\late.pdf'
    reply = send(run_a, payload(a, [late_path]))
    assert reply['complete']

    items = admin_ok('/logs?block=external&page=1')['items']
    assert items[0]['run_id'] == run_a and items[0]['status'] == 'interrupted'
    assert items[0]['path'] is None and items[0]['is_summary'] is True
    assert items[1]['run_id'] == run_a and items[1]['status'] == 'deleted'
    assert items[1]['path'] == late_path and items[1]['is_summary'] is False

    details = open_external_logs(page)
    rows = details.locator('tbody tr')
    top0, top1 = row_cells(rows.nth(0)), row_cells(rows.nth(1))
    assert top0[2] == 'Gián đoạn' and late_path not in top0[3], top0
    assert top1[2] == 'Đã xóa' and late_path in top1[3], top1
    details.scroll_into_view_if_needed()
    shot(page, 'b3-01-late-no-newer', full_page=True)
    return {'run_a': run_a, 'ui_top_two': [top0, top1],
            'api_top_two': [{'run_id': x['run_id'], 'status': x['status'], 'path': x['path'],
                             'is_summary': x['is_summary']} for x in items[:2]]}


def late_after_newer(page):
    settings = settings_for(r'D:\MayQuet')
    a, b = str(uuid4()), str(uuid4())
    run_a = queue_external()
    assert poll(a, settings)['id'] == run_a
    run_b = queue_external()
    with database() as db:
        assert db.execute("UPDATE cleanup_agent SET last_seen=now()-interval '11 minutes' WHERE agent_id=%s",
                          (a,)).rowcount == 1
    assert poll(b, settings)['id'] == run_b
    assert run_state(run_a)['status'] == 'interrupted'
    assert run_state(run_b)['status'] == 'running'

    b_path = r'D:\MayQuet\scan-b.pdf'
    late_path = r'D:\MayQuet\late.pdf'
    send(run_b, payload(b, [b_path]))
    assert run_state(run_b)['status'] == 'done'
    time.sleep(0.25)
    send(run_a, payload(a, [late_path]))

    with database() as db:
        b_finished = db.execute('SELECT finished_at FROM cleanup_runs WHERE id=%s', (run_b,)).fetchone()[0]
        late_created = db.execute('SELECT created_at FROM cleanup_log WHERE run_id=%s AND path=%s',
                                  (run_a, late_path)).fetchone()[0]
    assert late_created > b_finished, (late_created, b_finished)

    items = admin_ok('/logs?block=external&page=1')['items']
    actual_api = [(x['run_id'], x['status'], x['path'], x['is_summary']) for x in items[:4]]
    expected_api = [
        (run_b, 'done', None, True),
        (run_b, 'deleted', b_path, False),
        (run_a, 'interrupted', None, True),
        (run_a, 'deleted', late_path, False),
    ]
    assert actual_api == expected_api, (actual_api, expected_api)

    details = open_external_logs(page)
    rows = details.locator('tbody tr')
    top4 = [row_cells(rows.nth(i)) for i in range(4)]
    assert top4[0][2] == 'Hoàn tất' and '1 đã xóa' in top4[0][3], top4[0]
    assert top4[1][2] == 'Đã xóa' and b_path in top4[1][3], top4[1]
    assert top4[2][2] == 'Gián đoạn', top4[2]
    assert top4[3][2] == 'Đã xóa' and late_path in top4[3][3], top4[3]
    details.scroll_into_view_if_needed()
    shot(page, 'b3-02-late-after-newer', full_page=True)
    return {'run_a': run_a, 'run_b': run_b, 'late_after_b_finished': True,
            'late_created': late_created.isoformat(), 'b_finished': b_finished.isoformat(),
            'ui_top_four': top4}


def running_partial(page):
    settings = settings_for(r'D:\MayQuet')
    a = str(uuid4())
    run_r = queue_external()
    assert poll(a, settings)['id'] == run_r

    p1, p2 = r'D:\MayQuet\partial-1.pdf', r'D:\MayQuet\partial-2.pdf'
    part_reply = send(run_r, {'agent_id': a, 'complete': False, 'entries': [
        {'id': str(uuid4()), 'path': p1, 'status': 'deleted'}]})
    assert part_reply['complete'] is False
    state_mid = run_state(run_r)
    assert state_mid['status'] == 'running' and state_mid['finished_at'] is None, state_mid

    items_mid = admin_ok('/logs?block=external&page=1')['items']
    assert items_mid[0]['run_id'] == run_r and items_mid[0]['path'] == p1 and items_mid[0]['is_summary'] is False
    assert items_mid[1]['run_id'] != run_r and items_mid[1]['is_summary'] is True

    details = open_external_logs(page)
    rows = details.locator('tbody tr')
    mid_top2 = [row_cells(rows.nth(0)), row_cells(rows.nth(1))]
    assert mid_top2[0][2] == 'Đã xóa' and p1 in mid_top2[0][3], mid_top2[0]
    assert mid_top2[1][2] == 'Hoàn tất', mid_top2[1]
    shot(page, 'b3-03-running-partial', full_page=True)

    done_reply = send(run_r, {'agent_id': a, 'complete': True, 'entries': [
        {'id': str(uuid4()), 'path': p2, 'status': 'deleted'}]})
    assert done_reply['complete'] is True
    assert run_state(run_r)['status'] == 'done'

    items_done = admin_ok('/logs?block=external&page=1')['items']
    assert [(x['run_id'], x['status'], x['path'], x['is_summary']) for x in items_done[:3]] == [
        (run_r, 'done', None, True),
        (run_r, 'deleted', p2, False),
        (run_r, 'deleted', p1, False),
    ], items_done[:3]

    button(details, 'Làm mới nhật ký').click()
    expect(rows.nth(0).get_by_text('Hoàn tất', exact=True)).to_be_visible()
    expect(rows.nth(1)).to_contain_text(p2)
    expect(rows.nth(2)).to_contain_text(p1)
    done_top3 = [row_cells(rows.nth(i)) for i in range(3)]
    assert '2 đã xóa' in done_top3[0][3], done_top3[0]
    shot(page, 'b3-03-running-complete', full_page=True)
    return {'run': run_r, 'mid_top_two': mid_top2, 'done_top_three': done_top3}


def storage_wait_log(page):
    b2_result = storage_late(page)
    run_id = b2_result['run']

    view(page)
    section = page.get_by_role('region', name=FORMS)
    details = section.locator('details').first
    details.locator('summary').click()
    rows = details.locator('tbody tr')
    expect(rows.first).to_be_visible()

    first_cells = row_cells(rows.first)
    assert first_cells[2] == 'Hoàn tất' and '45 đã xóa' in first_cells[3], first_cells
    page1_api = admin_ok('/logs?block=forms&page=1')
    assert page1_api['items'][0]['run_id'] == run_id and page1_api['items'][0]['is_summary'] is True
    shot(page, 'b3-05-wait-page1', full_page=True)

    # Flip through pages to find the waiting row of this run.
    found_page = None
    wait_cells = None
    last_page = max(1, (page1_api['total'] + page1_api['page_size'] - 1) // page1_api['page_size'])
    for current_page in range(1, last_page + 1):
        matching = rows.filter(has_text=WAIT_TEXT)
        if matching.count() > 0:
            found_page = current_page
            wait_cells = row_cells(matching.first)
            api_page = admin_ok(f'/logs?block=forms&page={current_page}')
            api_wait = next(x for x in api_page['items'] if x['run_id'] == run_id and x['reason'] == WAIT_TEXT)
            assert api_wait['is_summary'] is False and api_wait['count'] is None and api_wait['path'] is None, api_wait
            assert wait_cells[2] == 'Lỗi', wait_cells
            assert wait_cells[3] == WAIT_TEXT, wait_cells
            for forbidden in ('đã xóa', 'bỏ qua', 'lỗi', '45', 'phiên', 'câu hỏi'):
                assert forbidden not in wait_cells[3].lower(), (forbidden, wait_cells)
            shot(page, 'b3-05-wait-row', full_page=True)
            break
        if current_page < last_page:
            next_btn = details.get_by_role('button', name='Trang sau')
            with page.expect_response(lambda res: '/cleanup/logs' in res.url and f'page={current_page + 1}' in res.url):
                next_btn.click()
            expect(details.get_by_text(f'Trang {current_page + 1}/{last_page}', exact=False)).to_be_visible()

    assert found_page is not None, 'Waiting row not found in form logs'
    return {'b2_02': b2_result, 'summary_row': first_cells, 'wait_row_page': found_page, 'wait_row': wait_cells}


def form_log_pagination(page):
    with database() as db:
        db_rows = db.execute('''
            SELECT l.id, l.run_id, l.path, l.status, l.reason, (l.path IS NULL AND l.status = r.status) AS is_summary
            FROM cleanup_log AS l JOIN cleanup_runs AS r ON r.id = l.run_id
            WHERE r.block = 'forms'
            ORDER BY r.finished_at DESC NULLS FIRST, r.id,
                     (l.path IS NULL AND l.status = r.status) DESC, l.created_at DESC, l.id DESC
        ''').fetchall()
    assert len(db_rows) > 40, f'Expected > 40 form log rows, got {len(db_rows)}'
    expected_ids = [row[0] for row in db_rows]

    view(page)
    section = page.get_by_role('region', name=FORMS)
    details = section.locator('details').first
    collected_ids = []
    page_counts = []

    with page.expect_response(lambda res: '/cleanup/logs' in res.url and 'block=forms' in res.url and 'page=1' in res.url) as first_resp:
        details.locator('summary').click()
    first_data = first_resp.value.json()
    total = first_data['total']
    page_size = first_data['page_size']
    last_page = max(1, (total + page_size - 1) // page_size)
    assert total == len(db_rows), (total, len(db_rows))

    current_data = first_data
    for current_page in range(1, last_page + 1):
        expect(details.get_by_text(f'Trang {current_page}/{last_page} · {total} mục', exact=True)).to_be_visible()
        ui_rows = details.locator('tbody tr')
        expect(ui_rows).to_have_count(len(current_data['items']))
        for idx, item in enumerate(current_data['items']):
            collected_ids.append(item['id'])
            if item['path']:
                expect(ui_rows.nth(idx)).to_contain_text(item['path'])
        page_counts.append({'page': current_page, 'count': len(current_data['items'])})
        next_btn = details.get_by_role('button', name='Trang sau')
        if current_page < last_page:
            with page.expect_response(
                lambda res, p=current_page + 1: '/cleanup/logs' in res.url and 'block=forms' in res.url and f'page={p}' in res.url
            ) as resp:
                next_btn.click()
            current_data = resp.value.json()
        else:
            expect(next_btn).to_be_disabled()

    assert len(collected_ids) == len(set(collected_ids)), 'Duplicate log IDs across pages'
    assert set(collected_ids) == set(expected_ids), (
        'Missing or extra IDs', set(expected_ids) - set(collected_ids), set(collected_ids) - set(expected_ids))
    assert collected_ids == expected_ids, 'Pagination order differs from DB order'
    return {'total_db': len(db_rows), 'pages': last_page, 'page_counts': page_counts,
            'duplicates': 0, 'missing': 0, 'exact_order_match': True}


def audit_b2_11_all(page):
    res = audit_order(page)
    for block in ('forms', 'external', 'chat'):
        items = admin_ok(f'/logs?block={block}&page=1')['items']
        top_run = items[0]['run_id']
        run_rows = [x for x in items if x['run_id'] == top_run]
        assert run_rows[0]['is_summary'] is True, (block, run_rows[0])
        assert all(x['is_summary'] is False for x in run_rows[1:]), (block, run_rows)
    return res


def audit_b2_11_interrupted_checked(page):
    res = interrupted_audit(page)
    details = page.get_by_role('region', name=EXTERNAL).locator('details').first
    rows = details.locator('tbody tr')
    cells_list = [row_cells(rows.nth(i)) for i in range(min(rows.count(), 6))]
    interrupted_idx = next(i for i, c in enumerate(cells_list) if c[2] == 'Gián đoạn')
    late_idx = next(i for i, c in enumerate(cells_list) if r'D:\MayQuet\late.pdf' in c[3])
    assert late_idx == interrupted_idx + 1, (interrupted_idx, late_idx, cells_list)
    return {**res, 'ui_interrupted_idx': interrupted_idx, 'ui_late_idx': late_idx,
            'ui_rows': cells_list[:4]}


def orphan_chat_query(page):
    subprocess.run([sys.executable, '-B', str(QA_DIR / 'seed.py'), '--web'], check=True)
    with database() as db:
        db.execute("UPDATE query_sessions SET last_accessed = (now() AT TIME ZONE 'UTC') - interval '2 minutes' "
                   "WHERE user_identifier = 'cleanup-qa-seed' AND right(session_id,4) IN ('0041','0042')")
        orphan_id = uuid4()
        db.execute('''
            INSERT INTO query_logs (id, session_id, query_text, query_type, answer_text, processing_time_ms, created_at)
            VALUES (%s, NULL, %s, 'initial', %s, 55, now() AT TIME ZONE 'UTC')
        ''', (orphan_id, 'Câu hỏi QA không gắn phiên', 'Câu trả lời QA không gắn phiên'))
        before_sessions = db.execute('SELECT count(*) FROM query_sessions').fetchone()[0]
        before_queries = db.execute('SELECT count(*) FROM query_logs').fetchone()[0]
    expected_del_sessions = before_sessions - 2
    expected_del_queries = before_queries - 8
    assert expected_del_sessions >= 6 and expected_del_queries >= 23, (before_sessions, before_queries)

    view(page)
    section = chat_section(page)
    expect(section.get_by_text(f'{before_sessions} phiên · {before_queries} câu hỏi', exact=True)).to_be_visible()
    button(section, 'Xóa ngay').click()
    expect(section.get_by_text(f'Đã xóa {expected_del_sessions} phiên và {expected_del_queries} câu hỏi.',
                               exact=True)).to_be_visible(timeout=20000)
    expect(section.get_by_text('2 phiên · 8 câu hỏi', exact=True)).to_be_visible()

    section.get_by_text('Nhật ký', exact=True).click()
    log_details = section.locator('details').last
    rows = log_details.locator('tbody tr')
    expect(rows.first).to_be_visible()

    items = admin_ok('/logs?block=chat&page=1')['items']
    summary_item = items[0]
    assert summary_item['status'] == 'done' and summary_item['is_summary'] is True, summary_item
    assert summary_item['summary'] == {'sessions': expected_del_sessions, 'queries': expected_del_queries}, summary_item
    orphan_item = next(x for x in items if x['run_id'] == summary_item['run_id'] and x['reason'] == ORPHAN_TEXT)
    assert orphan_item['is_summary'] is False and orphan_item['path'] is None and orphan_item['count'] == 1, orphan_item

    summary_cells = row_cells(rows.first)
    assert summary_cells[2] == 'Hoàn tất', summary_cells
    assert f'{expected_del_sessions} phiên' in summary_cells[3] and f'{expected_del_queries} câu hỏi' in summary_cells[3], summary_cells
    orphan_row = rows.filter(has_text=ORPHAN_TEXT).first
    expect(orphan_row).to_be_visible()
    orphan_cells = row_cells(orphan_row)
    assert orphan_cells[2] == 'Đã xóa', orphan_cells
    assert '1 câu hỏi' in orphan_cells[3] and ORPHAN_TEXT in orphan_cells[3], orphan_cells
    assert 'phiên ·' not in orphan_cells[3] and f'{expected_del_sessions} phiên' not in orphan_cells[3] and f'{expected_del_queries} câu hỏi' not in orphan_cells[3], orphan_cells

    log_details.scroll_into_view_if_needed()
    shot(page, 'b3-06-chat-orphan', full_page=True)
    return {'run_id': summary_item['run_id'], 'before': {'sessions': before_sessions, 'queries': before_queries},
            'summary_row': summary_cells, 'orphan_row': orphan_cells}


HEADER_MEASURE_JS = '''() => {
  const header = document.querySelector('header');
  if (!header) return {error: 'no header'};
  const container = header.firstElementChild;
  const titleEl = container.querySelector('h1, p');
  const rightEl = container.lastElementChild;
  const titleRange = document.createRange();
  titleRange.selectNodeContents(titleEl);
  const titleRects = [...titleRange.getClientRects()].filter(r => r.width > 0 && r.height > 0);
  const titleTextRight = Math.max(...titleRects.map(r => r.right));
  const titleTextLeft = Math.min(...titleRects.map(r => r.left));
  const titleBox = titleEl.getBoundingClientRect();

  const walker = document.createTreeWalker(rightEl, NodeFilter.SHOW_TEXT);
  let rightTextLeft = Infinity;
  let rightTextRight = -Infinity;
  const rightNodes = [];
  while (walker.nextNode()) {
    const node = walker.currentNode;
    const text = node.textContent.trim();
    if (!text) continue;
    const r = document.createRange();
    r.selectNodeContents(node);
    for (const rect of r.getClientRects()) {
      if (rect.width === 0 || rect.height === 0) continue;
      rightTextLeft = Math.min(rightTextLeft, rect.left);
      rightTextRight = Math.max(rightTextRight, rect.right);
      rightNodes.push({text, left: Math.round(rect.left * 10) / 10, right: Math.round(rect.right * 10) / 10});
    }
  }
  const backLink = container.querySelector('a[title="Trang chủ"]');
  const backRect = backLink ? backLink.getBoundingClientRect() : null;
  const rightBox = rightEl.getBoundingClientRect();
  return {
    innerWidth: window.innerWidth,
    scrollWidth: document.documentElement.scrollWidth,
    headerScrollWidth: header.scrollWidth,
    headerClientWidth: header.clientWidth,
    titleTag: titleEl.tagName,
    titleText: titleEl.textContent.trim(),
    titleLines: titleRects.length,
    titleBoxRight: Math.round(titleBox.right * 10) / 10,
    titleTextLeft: Math.round(titleTextLeft * 10) / 10,
    titleTextRight: Math.round(titleTextRight * 10) / 10,
    rightBoxLeft: Math.round(rightBox.left * 10) / 10,
    rightTextLeft: Math.round(rightTextLeft * 10) / 10,
    rightTextRight: Math.round(rightTextRight * 10) / 10,
    textGapPx: Math.round((rightTextLeft - titleTextRight) * 10) / 10,
    boxToRightTextGapPx: Math.round((rightTextLeft - titleBox.right) * 10) / 10,
    hasBackButton: Boolean(backLink),
    backButtonRight: backRect ? Math.round(backRect.right * 10) / 10 : null,
    rightNodes,
  };
}'''


def check_headers(page):
    admin_pages = [
        ('dashboard', '/admin', lambda p: expect(p.get_by_role('heading', name='Tổng quan hệ thống')).to_be_visible()),
        ('collections', '/admin/collections', lambda p: expect(p.get_by_role('heading', name='QA Bộ thủ tục 01')).to_be_visible()),
        ('cleanup', '/admin/cleanup', lambda p: expect(p.get_by_role('region', name=FORMS).locator('tbody tr').first).to_be_visible()),
    ]
    viewports = [(1440, 1000), (1280, 900), (1024, 800)]
    results = []
    for slug, path, wait_ready in admin_pages:
        for width, height in viewports:
            page.set_viewport_size({'width': width, 'height': height})
            goto(page, path)
            wait_ready(page)
            page.wait_for_timeout(250)
            m = page.evaluate(HEADER_MEASURE_JS)
            entry = {'page': slug, 'path': path, 'viewport': f'{width}x{height}', **m}
            results.append(entry)
            if width in (1440, 1024):
                shot(page, f'b3-08-header-{slug}-{width}')
            assert m['scrollWidth'] <= m['innerWidth'], entry
            assert m['textGapPx'] > 0, entry
            assert m['backButtonRight'] is not None and m['backButtonRight'] <= m['innerWidth'], entry

    # Public /chat at 1440px
    page.set_viewport_size({'width': 1440, 'height': 1000})
    goto(page, '/chat')
    expect(page.locator('textarea').first).to_be_visible(timeout=15000)
    page.wait_for_timeout(250)
    chat_m = page.evaluate(HEADER_MEASURE_JS)
    chat_entry = {'page': 'chat', 'path': '/chat', 'viewport': '1440x1000', **chat_m}
    results.append(chat_entry)
    shot(page, 'b3-08-header-chat-1440')
    assert chat_m['scrollWidth'] <= chat_m['innerWidth'], chat_entry
    assert chat_m['titleTag'] == 'P' and chat_m['hasBackButton'] is False, chat_entry
    assert chat_m['textGapPx'] > 0, chat_entry
    return {'measurements': results}


def main():
    cases = {
        'b3-08-headers': check_headers,
        'b3-09-b2-10': layout,
        'b3-01-late-no-newer': late_no_newer,
        'b3-02-late-after-newer': late_after_newer,
        'b3-03-running-partial': running_partial,
        'b3-05-storage-wait': storage_wait_log,
        'b3-07-pagination': form_log_pagination,
        'b3-04-b2-11': audit_b2_11_all,
        'b3-04-b2-11-interrupted': audit_b2_11_interrupted_checked,
        'b3-06-orphan-query': orphan_chat_query,
    }
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cases', nargs='*', choices=list(cases.keys()), default=None)
    args = parser.parse_args()
    selected = args.cases if args.cases else list(cases.keys())

    browser.REPORT = browser.REPORT.with_name('cleanup-qa-b3')
    browser.REPORT.mkdir(parents=True, exist_ok=True)
    tmp = browser.RUNTIME / 'b3-browser-temp'
    tmp.mkdir(parents=True, exist_ok=True)
    os.environ.update(TMP=str(tmp), TEMP=str(tmp), TMPDIR=str(tmp), DOCKER_CONTEXT='desktop-linux',
                      COMPOSE_DISABLE_ENV_FILE='1')
    chrome = Path(r'C:\Program Files\Google\Chrome\Application\chrome.exe')
    with sync_playwright() as playwright:
        context = playwright.chromium.launch_persistent_context(
            browser.RUNTIME / 'b3-browser-profile', executable_path=chrome, headless=True,
            viewport={'width': 1440, 'height': 1000}, timezone_id='Asia/Ho_Chi_Minh', locale='vi-VN',
            args=['--disable-background-networking', '--no-default-browser-check', '--no-first-run'])
        try:
            context.route('**/*', browser.local_only)
            page = context.pages[0]
            page.set_default_timeout(12000)
            page.on('dialog', lambda dialog: dialog.dismiss())
            goto(page, '/admin/login')
            page.evaluate('localStorage.clear()')
            browser.login(page)
            for case in selected:
                browser.run_case(page, case, cases[case])
        finally:
            context.close()
    if browser.CASES:
        sys.exit(1)


if __name__ == '__main__':
    main()
