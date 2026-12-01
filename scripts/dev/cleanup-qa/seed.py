"""Populate the fixed, loopback-only LegalRAG cleanup QA project."""

import io
import argparse
import json
import random
from datetime import timedelta
from urllib.error import HTTPError
from urllib.parse import urlencode, urlsplit
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener
from uuid import UUID, uuid5

import psycopg
from docx import Document


QA_BUCKET = 'qa-legal-documents'
QA_NAMESPACE = UUID('cad133a3-b98e-40be-88b8-30e87749e148')
QA_PORTS = {19001, 19002, 19010, 19015, 19100}
DOCX_MIME = 'application/vnd.openxmlformats-officedocument.wordprocessingml.document'


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def request(port, path, method='GET', body=None, headers=None):
    url = f'http://127.0.0.1:{port}{path}'
    target = urlsplit(url)
    if port not in QA_PORTS or target.netloc != f'127.0.0.1:{port}' or not path.startswith('/'):
        raise ValueError('Only fixed cleanup QA loopback endpoints are allowed')
    opener = build_opener(ProxyHandler({}), NoRedirect())
    try:
        result = opener.open(Request(url, data=body, headers=headers or {}, method=method), timeout=30)
    except HTTPError as error:
        result = error
    with result:
        return result.status, result.headers, result.read()


def database():
    connection = psycopg.connect(
        host='127.0.0.1', port=15532, dbname='qa-legalrag', user='qa-legalrag',
        password='qa-postgres-baseline-only', sslmode='disable', connect_timeout=5,
    )
    if connection.execute('SELECT current_database(), current_user').fetchone() != ('qa-legalrag', 'qa-legalrag'):
        connection.close()
        raise RuntimeError('Expected the dedicated cleanup QA database')
    return connection


def fixture_id(name):
    return uuid5(QA_NAMESPACE, name)


def docx_fixture(title, index=0, template=False):
    document = Document()
    document.core_properties.author = 'Cleanup QA'
    document.add_heading(title, level=1)
    if template:
        document.add_paragraph('Tên người dùng thử: {{qa_name}}')
    else:
        rng = random.Random(index)
        document.add_paragraph('Dữ liệu giả ' + ''.join(rng.choices('abcdefghijklm0123456789', k=91 * index)))
    buffer = io.BytesIO()
    document.save(buffer)
    return buffer.getvalue()


def pdf_fixture(index):
    stream = f'BT /F1 16 Tf 72 720 Td (Cleanup QA - Fake PDF {index}) Tj ET\n'.encode()
    objects = [
        b'<< /Type /Catalog /Pages 2 0 R >>',
        b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] '
        b'/Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
        b'<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
        f'<< /Length {len(stream)} >>\nstream\n'.encode() + stream + b'endstream',
    ]
    result = bytearray(b'%PDF-1.4\n')
    offsets = [0]
    for index, content in enumerate(objects, 1):
        offsets.append(len(result))
        result.extend(f'{index} 0 obj\n'.encode() + content + b'\nendobj\n')
    xref_offset = len(result)
    result.extend(f'xref\n0 {len(offsets)}\n0000000000 65535 f \n'.encode())
    for offset in offsets[1:]:
        result.extend(f'{offset:010d} 00000 n \n'.encode())
    result.extend(f'trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{xref_offset}\n%%EOF\n'.encode())
    return bytes(result)


def upload(folder, filename, payload, mime):
    boundary = 'cleanup-qa-fake-fixture-796e'
    header = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{filename}"\r\n'
              f'Content-Type: {mime}\r\n\r\n').encode('utf-8')
    status, _, raw = request(19010, '/upload?' + urlencode({'folder': folder}), method='POST',
                             body=header + payload + f'\r\n--{boundary}--\r\n'.encode(),
                             headers={'Content-Type': f'multipart/form-data; boundary={boundary}'})
    if status != 201:
        raise RuntimeError(f'QA upload failed for {folder}/{filename}: HTTP {status} {raw!r}')
    response = json.loads(raw)
    if response['bucket'] != QA_BUCKET or response['file_path'] != f'{folder}/{filename}':
        raise RuntimeError('Unexpected QA bucket or object key')
    return response['file_path']


def seed_database(db, web=False):
    slugs = ['quy_trinh_cap_ho_tich', 'quy_trinh_boi_thuong_nn']
    collection_ids = []
    for index, slug in enumerate(slugs, 1):
        collection = db.execute('''
            INSERT INTO collections (name, display_name, description) VALUES (%s, %s, %s)
            ON CONFLICT (name) DO UPDATE SET display_name = EXCLUDED.display_name,
                description = EXCLUDED.description RETURNING id
        ''', (slug, f'QA Bộ thủ tục {index:02}', 'Dữ liệu giả kiểm tra phần A')).fetchone()
        collection_ids.append(collection[0])

    for index in range(1, 4):
        document_id = fixture_id(f'document-{index}')
        filename = f'qa-van-ban-{index:02}.pdf'
        pdf = pdf_fixture(index)
        file_path = upload('documents', filename, pdf, 'application/pdf')
        db.execute('''
            INSERT INTO documents (id, collection_id, title, filename, file_path, file_size)
            VALUES (%s, %s, %s, %s, %s, %s)
            ON CONFLICT (id) DO UPDATE SET title = EXCLUDED.title, file_path = EXCLUDED.file_path,
                file_size = EXCLUDED.file_size
        ''', (document_id, collection_ids[(index - 1) % 2], f'QA Văn bản {index:02}', filename, file_path, len(pdf)))
        if index <= 2:
            name = f'QA Mẫu Word {index:02}'
            filename = f'qa-mau-word-{index:02}.docx'
            path = upload(f'forms/{document_id}', filename, docx_fixture(name, template=True), DOCX_MIME)
            db.execute('''
                INSERT INTO forms (id, document_id, form_name, template_path) VALUES (%s, %s, %s, %s)
                ON CONFLICT (id) DO UPDATE SET form_name = EXCLUDED.form_name, template_path = EXCLUDED.template_path
            ''', (fixture_id(f'form-{index}'), document_id, name, path))

    now = db.execute("SELECT now() AT TIME ZONE 'UTC'").fetchone()[0]
    session_ids = []
    for days_ago, counter, age in [(0, 41, 2), (0, 42, 4), (0, 50 if web else 1, 90), (0, 2, 100),
                                   (1, 1, 120), (1, 2, 130), (2, 1, 140), (2, 2, 150)]:
        day = now - timedelta(days=days_ago)
        created = day if days_ago == 0 else day.replace(hour=12, minute=0, second=0)
        last_accessed = day - timedelta(minutes=age)
        session_id = f'{day:%Y%m%d}_{counter:04}'
        db.execute('''
            INSERT INTO query_sessions (session_id, created_at, last_accessed, user_identifier)
            VALUES (%s, %s, %s, 'cleanup-qa-seed')
            ON CONFLICT (session_id) DO UPDATE SET created_at = EXCLUDED.created_at,
                last_accessed = EXCLUDED.last_accessed, user_identifier = EXCLUDED.user_identifier
        ''', (session_id, min(created, last_accessed), last_accessed))
        session_ids.append((session_id, created))

    for index in range(1, 31):
        session_id, created = session_ids[(index - 1) % len(session_ids)]
        db.execute('''
            INSERT INTO query_logs (id, session_id, query_text, query_type, answer_text, processing_time_ms, created_at)
            VALUES (%s, %s, %s, 'initial', %s, %s, %s)
            ON CONFLICT (id) DO UPDATE SET session_id = EXCLUDED.session_id, created_at = EXCLUDED.created_at
        ''', (fixture_id(f'query-{index}'), session_id, f'Câu hỏi QA giả {index:02}',
              f'Câu trả lời QA giả {index:02}', 49 + index, created))
    db.execute("DELETE FROM query_sessions s WHERE s.user_identifier = 'cleanup-qa-seed' "
               "AND NOT (s.session_id = ANY(%s)) AND NOT EXISTS "
               "(SELECT FROM query_logs l WHERE l.session_id = s.session_id)", ([row[0] for row in session_ids],))
    if web:
        db.execute("DELETE FROM form_submissions WHERE output_file_path = 'user_forms/qa-api-save/qa-direct-save.docx'")
        db.execute('DELETE FROM query_sessions s WHERE s.session_id = %s AND s.user_identifier IS NULL '
                   'AND NOT EXISTS (SELECT FROM query_logs l WHERE l.session_id = s.session_id)', (f'{now:%Y%m%d}_0043',))
    return [row[0] for row in session_ids]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--web', action='store_true', help='Restore the 45-object web QA fixture, including a corrupt DOCX')
    args = parser.parse_args()
    status, _, body = request(19010, '/health')
    if status != 200 or not json.loads(body)['storage_connected']:
        raise RuntimeError('QA storage is unavailable')
    if args.web:
        for key in ('user_forms/qa-api-save/qa-direct-save.docx', 'user_forms/qa-session-03/qa-phieu-43.docx'):
            status, _, body = request(19010, '/delete?' + urlencode({'file_path': key}), method='DELETE')
            if status != 200 or not json.loads(body)['success']:
                raise RuntimeError(f'Could not reset QA fixture {key}')
    with database() as db:
        sessions = seed_database(db, args.web)
        for index in range(1, 46):
            folder = f'user_forms/qa-session-{(index - 1) % 8 + 1:02}'
            filename = f'qa-phieu-{index:02}.docx'
            if index <= 5:
                filename = f'{index:012}_{filename}'
            if index == 6:
                filename = 'Phiếu thử có dấu.docx'
            if args.web and index == 43:
                folder = 'user_forms'
            if args.web and index == 44:
                upload(folder, filename, b'Synthetic corrupt DOCX for cleanup QA\n', DOCX_MIME)
                continue
            if index == 45:
                upload(folder, 'qa-phieu-45.txt', b'Cleanup QA non-Word fixture\n', 'text/plain')
                continue
            upload(folder, filename, docx_fixture(f'QA phiếu đã điền {index:02}', index=index), DOCX_MIME)
        counts = db.execute('''SELECT (SELECT count(*) FROM collections), (SELECT count(*) FROM documents),
            (SELECT count(*) FROM forms), (SELECT count(*) FROM query_sessions),
            (SELECT count(*) FROM query_logs), (SELECT count(*) FROM admin_users)''').fetchone()
    print(json.dumps({'collections/documents/forms/sessions/logs/admin_users': counts,
                      'seed_sessions': sessions, 'seeded_user_form_keys': 45}, ensure_ascii=False))


if __name__ == '__main__':
    main()
