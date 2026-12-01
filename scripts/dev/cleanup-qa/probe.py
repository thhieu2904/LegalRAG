"""Record non-browser checks against the fixed cleanup QA services."""

import argparse
import base64
import json
from datetime import datetime, timezone
from io import BytesIO
from urllib.parse import quote, urlencode

from docx import Document

from seed import database, docx_fixture, fixture_id, request


def api(port, path, payload=None):
    if payload is None:
        status, _, body = request(port, path)
    else:
        status, _, body = request(port, path, method='POST', body=json.dumps(payload).encode('utf-8'),
                                  headers={'Content-Type': 'application/json'})
    return status, json.loads(body)


def emit(result):
    print(json.dumps(result, ensure_ascii=False))


def health():
    with database() as db:
        db_info = db.execute('''SELECT current_database(), current_user,
            array(SELECT extname::text FROM pg_extension WHERE extname IN ('vector', 'uuid-ossp') ORDER BY extname),
            (SELECT count(*) FROM admin_users)''').fetchone()
    emit({'postgres': db_info})
    status, _, _ = request(19100, '/minio/health/live')
    emit({'minio': status})
    assert status == 200
    for service, port in {'storage': 19010, 'form': 19015, 'admin': 19001, 'query': 19002}.items():
        status, data = api(port, '/health')
        emit({service: {'http': status, 'body': data}})
        assert status == 200 and data['status'] == 'healthy', service


def session_state():
    with database() as db:
        logs, sessions, todays_max = db.execute('''SELECT (SELECT count(*) FROM query_logs),
            (SELECT count(*) FROM query_sessions), (SELECT max(session_id) FROM query_logs
            WHERE session_id LIKE to_char(now() AT TIME ZONE 'UTC', 'YYYYMMDD') || '_%')''').fetchone()
        first_id = db.execute("SELECT to_char(now() AT TIME ZONE 'UTC', 'YYYYMMDD') || '_0001'").fetchone()[0]
        first = db.execute('SELECT created_at, last_accessed FROM query_sessions WHERE session_id = %s',
                           (first_id,)).fetchone()
    emit({'query_logs': logs, 'query_sessions': sessions, 'today_max_log_session_id': todays_max,
          'first_session_today': first_id,
          'first_session_times_utc': [value.isoformat() for value in first] if first else None})


def clear_logs():
    with database() as db:
        actual = db.execute('SELECT id FROM query_logs').fetchall()
        expected = {fixture_id(f'query-{index}') for index in range(1, 31)}
        if {row[0] for row in actual} != expected:
            raise RuntimeError('Expected exactly the 30 synthetic log IDs before this QA-only deletion')
        cursor = db.execute('DELETE FROM query_logs WHERE id = ANY(%s)', (list(expected),))
        emit({'deleted_fake_query_logs': cursor.rowcount})
    session_state()


def start_session():
    status, data = api(19002, '/session/start', {})
    emit({'http': status, **data})
    assert status == 200 and data['success']


def save_form():
    prefix = '/list?' + urlencode({'prefix': 'user_forms/'})
    before_status, before = api(19010, prefix)
    assert before_status == 200
    payload = docx_fixture('QA gọi trực tiếp forms/save', index=1)
    expected_path = 'user_forms/qa-api-save/qa-direct-save.docx'
    status, data = api(19002, '/forms/save', {
        'file_bytes': base64.b64encode(payload).decode('ascii'), 'session_id': 'qa-api-save',
        'form_id': str(fixture_id('form-1')), 'form_name': 'qa direct save',
    })
    after_status, after = api(19010, prefix)
    assert after_status == 200
    stored_status, _, stored_bytes = request(19010, '/download?' + urlencode({'file_path': expected_path}))
    with database() as db:
        submissions = db.execute('SELECT count(*) FROM form_submissions WHERE output_file_path = %s',
                                 (expected_path,)).fetchone()[0]
    emit({'http': status, 'response': data, 'user_forms_before': before['total'], 'user_forms_after': after['total'],
          'minio_roundtrip': stored_status == 200 and stored_bytes == payload, 'submissions': submissions})
    assert status == 200 and data['success'] and data['saved_path'] == expected_path
    assert stored_status == 200 and stored_bytes == payload


def admin_headers():
    status, data = api(19001, '/auth/login', {'username': 'qa-admin', 'password': 'qa-admin-baseline-only'})
    assert status == 200
    return {'Authorization': 'Bearer ' + data['access_token']}


def admin_downloads():
    headers = admin_headers()
    for session, filename in [('qa-session-02', '000000000002_qa-phieu-02.docx'),
                              ('qa-session-06', 'Phiếu thử có dấu.docx')]:
        key = f'user_forms/{session}/{filename}'
        original_status, _, original = request(19010, '/download?' + urlencode({'file_path': key}))
        admin_status, admin_headers, received = request(19001, f'/admin/user-forms/{session}/download/{quote(filename)}',
                                                       headers=headers)
        assert original_status == 200 and Document(BytesIO(original)).paragraphs[0].text.startswith('QA phiếu đã điền')
        emit({'key': key, 'storage_http': original_status, 'storage_word_opens': True,
              'admin_http': admin_status, 'admin_content_type': admin_headers.get('Content-Type'),
              'identical_bytes': received == original})


def recent_query_time():
    status, _, raw = request(19001, '/admin/recent-queries?limit=1', headers=admin_headers())
    assert status == 200
    recent = json.loads(raw)['queries'][0]
    created = datetime.fromisoformat(recent['created_at'])
    emit({'qa_query': recent['query_text'], 'api_created_at': recent['created_at'],
          'has_utc_offset': created.tzinfo is not None,
          'age_seconds_at_probe_if_utc': round((datetime.now(timezone.utc) - created.replace(tzinfo=timezone.utc)).total_seconds())})


def main():
    probes = {'health': health, 'sessions': session_state, 'clear-qa-logs': clear_logs,
              'start-session': start_session, 'save-form': save_form, 'admin-downloads': admin_downloads,
              'recent-query-time': recent_query_time}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=probes)
    probes[parser.parse_args().action]()


if __name__ == '__main__':
    main()
