import asyncio
import importlib
import os
import sys
from unittest import TestCase
from unittest.mock import MagicMock, patch

import httpx

for name in ('psycopg2', 'psycopg2.extras', 'jose', 'bcrypt', 'docx', 'docx.oxml', 'docx.oxml.ns'):
    try:
        importlib.import_module(name)
    except ModuleNotFoundError:
        sys.modules[name] = MagicMock()
for name in ('JWT_SECRET_KEY', 'ADMIN_USERNAME', 'ADMIN_PASSWORD'):
    os.environ.setdefault(name, 'qa-test')

from src import main  # noqa: E402

ITEM = '11111111-1111-4111-8111-111111111111'


class StorageDeleteTests(TestCase):
    """Runs the admin endpoints against a stand-in with storage-service's real routes."""

    def run_endpoint(self, call, rows):
        stored = {'documents/d/a.pdf', 'forms/d/a.docx'}

        def storage(request):
            if request.method == 'DELETE' and request.url.path == '/delete':
                stored.discard(request.url.params['file_path'])
                return httpx.Response(200, json={'success': True})
            return httpx.Response(404)

        cursor = MagicMock()
        cursor.fetchone.side_effect = rows
        connection = MagicMock()
        connection.cursor.return_value = cursor
        real_client = httpx.AsyncClient
        with patch.object(main, 'get_db_connection', return_value=connection), \
                patch.object(main, 'log_admin_action'), \
                patch.object(main.httpx, 'AsyncClient',
                             lambda **_: real_client(transport=httpx.MockTransport(storage))):
            return asyncio.run(call()), stored

    def document(self, *rest):
        return [{'id': ITEM, 'title': 'QA', 'filename': 'a.pdf', 'collection_id': 'c',
                 'file_path': 'documents/d/a.pdf', 'chunk_count': 0}, {'chunk_count': 0}, *rest]

    def form(self, *rest):
        return [{'id': ITEM, 'form_name': 'QA', 'template_path': 'forms/d/a.docx', 'document_id': 'd'}, *rest]

    def test_deleting_document_removes_its_pdf(self):
        result, stored = self.run_endpoint(lambda: main.delete_document(ITEM), self.document({'shared': False}))
        self.assertTrue(result['file_deleted'])
        self.assertEqual(stored, {'forms/d/a.docx'})

    def test_deleting_form_removes_its_template(self):
        result, stored = self.run_endpoint(lambda: main.delete_form(ITEM), self.form({'shared': False}))
        self.assertTrue(result['file_deleted'])
        self.assertEqual(stored, {'documents/d/a.pdf'})

    def test_file_used_by_another_record_is_kept(self):
        _, stored = self.run_endpoint(lambda: main.delete_document(ITEM), self.document({'shared': True}))
        self.assertIn('documents/d/a.pdf', stored)
        _, stored = self.run_endpoint(lambda: main.delete_form(ITEM), self.form({'shared': True}))
        self.assertIn('forms/d/a.docx', stored)
