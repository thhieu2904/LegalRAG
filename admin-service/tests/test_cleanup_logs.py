import sqlite3
import sys
from contextlib import contextmanager
from unittest import TestCase
from unittest.mock import MagicMock, Mock

try:
    import psycopg2.extras  # noqa: F401
except ModuleNotFoundError:
    sys.modules['psycopg2'] = MagicMock()
    sys.modules['psycopg2.extras'] = MagicMock()

from src.cleanup.database import CleanupDatabase


class LogOrderTests(TestCase):
    """Runs the real log query. SQLite accepts the same SQL apart from the placeholder."""

    def setUp(self):
        self.connection = sqlite3.connect(':memory:')
        self.addCleanup(self.connection.close)
        self.connection.row_factory = lambda cursor, row: {
            column[0]: value for column, value in zip(cursor.description, row)}
        self.connection.executescript('''
            CREATE TABLE cleanup_runs (id, block, source, status, summary, finished_at);
            CREATE TABLE cleanup_log (id, run_id, path, status, reason, count, created_at);''')

    def add_run(self, run_id, status, finished_at, *entries):
        self.connection.execute('INSERT INTO cleanup_runs VALUES (?,?,?,?,?,?)',
                                (run_id, 'external', 'admin', status, '{}', finished_at))
        for number, (path, entry_status, created_at) in enumerate(entries):
            self.connection.execute('INSERT INTO cleanup_log VALUES (?,?,?,?,?,?,?)',
                                    (f'{run_id}-{number}', run_id, path, entry_status, None, None, created_at))

    def items(self):
        database = CleanupDatabase(Mock())

        class Cursor:
            def __init__(self, cursor):
                self.cursor = cursor
                self.fetchone, self.fetchall = cursor.fetchone, cursor.fetchall

            def execute(self, sql, values):
                self.cursor.execute(sql.replace('%s', '?'), values)

        @contextmanager
        def transaction():
            yield Cursor(self.connection.cursor())
        database.transaction = transaction
        return database.logs('external', 1)['items']

    def test_late_result_stays_below_the_summary_of_its_run(self):
        self.add_run('old', 'interrupted', '09:38', (None, 'interrupted', '09:38'), ('late.pdf', 'deleted', '09:39'))
        self.add_run('new', 'done', '09:40', ('scan.pdf', 'deleted', '09:40'), (None, 'done', '09:40'))
        self.assertEqual([(item['run_id'], item['path']) for item in self.items()],
                         [('new', None), ('new', 'scan.pdf'), ('old', None), ('old', 'late.pdf')])

    def test_result_later_than_a_newer_run_stays_with_its_own_run(self):
        self.add_run('old', 'interrupted', '09:38', (None, 'interrupted', '09:38'), ('late.pdf', 'deleted', '09:45'))
        self.add_run('new', 'done', '09:40', ('scan.pdf', 'deleted', '09:40'), (None, 'done', '09:40'))
        self.assertEqual([(item['run_id'], item['path']) for item in self.items()],
                         [('new', None), ('new', 'scan.pdf'), ('old', None), ('old', 'late.pdf')])

    def test_unfinished_run_comes_first(self):
        self.add_run('running', 'running', None, ('a.pdf', 'deleted', '09:30'))
        self.add_run('done', 'done', '09:40', (None, 'done', '09:40'))
        self.assertEqual([item['run_id'] for item in self.items()], ['running', 'done'])

    def test_only_the_closing_entry_is_the_summary(self):
        # Waiting notes and queries without a session have no path either.
        self.add_run('r', 'done', '09:40', (None, 'error', '09:37'), (None, 'deleted', '09:39'), (None, 'done', '09:40'))
        self.assertEqual([(item['status'], bool(item.get('is_summary'))) for item in self.items()],
                         [('done', True), ('deleted', False), ('error', False)])
