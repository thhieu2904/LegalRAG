import sys
import time
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from unittest import TestCase
from unittest.mock import MagicMock, Mock

try:
    import psycopg2.extras  # noqa: F401
except ModuleNotFoundError:
    sys.modules['psycopg2'] = MagicMock()
    sys.modules['psycopg2.extras'] = MagicMock()

from src.cleanup.worker import CleanupWorker, StorageUnavailable


class FakeRuns:
    """Keeps scheduled runs in memory with the same claim rules as Postgres."""

    def __init__(self, source):
        self.source = source
        self.slots = {}
        self.finished = []
        self.notes = []

    @contextmanager
    def leader(self):
        yield True

    def initialize(self):
        pass

    def interrupted_forms(self):
        return []

    def finish_interrupted(self):
        pass

    def retain_logs(self):
        pass

    def enabled_settings(self):
        if self.source != 'schedule':
            return []
        return [{'block': 'forms', 'times': ['00:00'], 'version': 1,
                 'updated_at': datetime.now(timezone.utc) - timedelta(days=3)}]

    def enqueue(self, block, *, slot=None, version=None, keys=None):
        if slot in self.slots:
            return None
        self.slots[slot] = {'id': 'run-1', 'block': block, 'source': self.source,
                            'status': 'pending', 'work': {'keys': keys}}
        return 'run-1'

    def claim_internal(self):
        for run in self.slots.values():
            if run['status'] == 'pending':
                run['status'] = 'running'
                return run
        return None

    def postpone(self, run_id, reason):
        self.notes.append(reason)
        for run in self.slots.values():
            run['status'] = 'pending'

    def begin_form(self, run_id, path):
        return path

    def finish_form(self, entry_id, status, reason=None):
        pass

    def finish_run(self, run_id, status, summary, reason=None):
        self.finished.append(status)
        for run in self.slots.values():
            run['status'] = status


class StartupRecoveryTests(TestCase):
    def test_database_not_ready_at_boot_is_retried(self):
        db = FakeRuns('schedule')
        db.initialize = Mock(side_effect=[Exception('starting up'), None])
        worker = CleanupWorker(db, Mock(list_forms=Mock(return_value=[])))
        worker.initialize()
        self.assertFalse(worker.ready)
        worker.tick()
        self.assertTrue(worker.ready)

    def test_service_keeps_running_the_loop_when_database_is_down_at_boot(self):
        from fastapi import FastAPI
        from fastapi.testclient import TestClient
        from src.routers.cleanup import install_cleanup
        app = FastAPI()
        connect = Mock(side_effect=Exception('starting up'))
        install_cleanup(app, connect, 'http://storage', 'http://form')
        with TestClient(app):
            deadline = time.monotonic() + 6
            while connect.call_count < 2 and time.monotonic() < deadline:
                time.sleep(.1)
        self.assertGreaterEqual(connect.call_count, 2)

    def test_scheduled_run_waits_for_storage_then_deletes(self):
        db = FakeRuns('schedule')
        storage = Mock()
        storage.list_forms.side_effect = StorageUnavailable('down')
        worker = CleanupWorker(db, storage)
        worker.ready = True
        worker.tick()
        self.assertEqual(db.finished, [])
        storage.delete.assert_not_called()
        storage.list_forms.side_effect = [[{'path': 'user_forms/s/a.docx'}], []]
        worker.tick()
        storage.delete.assert_called_once_with('user_forms/s/a.docx')
        self.assertEqual(db.finished, ['done'])

    def test_unavailable_storage_does_not_spin_inside_one_tick(self):
        db = FakeRuns('schedule')
        storage = Mock()
        storage.list_forms.side_effect = StorageUnavailable('down')
        worker = CleanupWorker(db, storage)
        worker.ready = True
        worker.tick()
        self.assertEqual(storage.list_forms.call_count, 1)

    def test_manual_delete_reports_storage_failure_immediately(self):
        db = FakeRuns('admin')
        db.enqueue('forms', keys=['user_forms/s/a.docx'])
        storage = Mock()
        storage.delete.side_effect = StorageUnavailable('down')
        worker = CleanupWorker(db, storage)
        worker.ready = True
        worker.tick()
        self.assertEqual(db.finished, ['failed'])


class ExternalRunTests(TestCase):
    def test_ordinary_file_names_inside_directory_are_accepted(self):
        from src.cleanup.policy import contains_file
        for name in ('scan.pdf', 'scan~1.pdf', 'HoSo~12', 'aux.pdf', r'docker\a.pdf', r'.git\x', 'Đơn xin.pdf'):
            with self.subTest(name=name):
                self.assertTrue(contains_file(r'D:\MayQuet', 'D:\\MayQuet\\' + name))
        self.assertTrue(contains_file(r'D:\MayQuet', r'd:\mayquet\scan.pdf'))
        # casefold() lengthens this name. The folder comparison must not shift the file name.
        self.assertTrue(contains_file(r'D:\Straße', r'D:\Straße\scan.pdf'))
        self.assertFalse(contains_file(r'D:\Straße', r'D:\Strasse\scan.pdf'))

    def test_paths_outside_directory_are_rejected(self):
        from src.cleanup.policy import contains_file
        for path in (r'D:\MayQuet', 'D:\\MayQuet\\', r'D:\MayQuet2\a.pdf', r'D:\MayQuet\..\x.pdf',
                     r'D:\MayQuet\a\..\..\x.pdf', r'C:\MayQuet\a.pdf', r'\\host\MayQuet\a.pdf',
                     'D:\\MayQuet\\a\0.pdf', r'D:\MayQuet\a.pdf:stream', 'a.pdf'):
            with self.subTest(path=path):
                self.assertFalse(contains_file(r'D:\MayQuet', path))

    def test_running_external_run_never_blocks_forever(self):
        from src.cleanup import policy
        action = getattr(policy, 'external_run_action', lambda *_: 'wait')
        self.assertEqual(action('a', 3, 'a', 3, False), 'resume')
        self.assertEqual(action('a', 3, 'b', 3, False), 'wait')
        # The app was reinstalled, so the first agent never comes back.
        self.assertEqual(action('a', 3, 'b', 3, True), 'abandon')
        # The directory changed after the run was claimed.
        self.assertEqual(action('a', 3, 'a', 4, False), 'abandon')

    def poll_with_running_run(self, agent_id, validation, owner_gone=False):
        from src.cleanup.database import CleanupDatabase
        cursor = MagicMock()
        settings = {'version': 2, 'directory': r'D:\MayQuet', 'include_subdirectories': False}
        cursor.fetchone.side_effect = [settings, {'id': 'r', 'claimed_by': 'a', 'settings_version': 1,
                                                  'source': 'admin', 'owner_gone': owner_gone}]
        cursor.fetchall.return_value = []
        db = CleanupDatabase(Mock())
        db.complete = Mock()

        @contextmanager
        def transaction():
            yield cursor
        db.transaction = transaction
        reply = db.poll_agent(agent_id, validation)
        self.assertIsNone(reply['run'])
        claims = [call for call in cursor.execute.call_args_list if "status = 'running', claimed_by" in call.args[0]]
        self.assertEqual(claims, [])
        return [call.args[2] for call in db.complete.call_args_list]

    def test_invalid_folder_in_new_settings_still_closes_the_old_run(self):
        report = {'version': 2, 'state': 'invalid', 'file_count': None, 'reason': 'x'}
        self.assertEqual(self.poll_with_running_run('a', report), ['interrupted'])
        self.assertEqual(self.poll_with_running_run('b', report), [])
        self.assertEqual(self.poll_with_running_run('b', report, owner_gone=True), ['interrupted'])
        # A poll without a report for the current settings never ends a run.
        self.assertEqual(self.poll_with_running_run('a', None), [])
        self.assertEqual(self.poll_with_running_run('a', {**report, 'version': 1}), [])

    def test_late_results_of_abandoned_run_are_still_logged(self):
        from src.cleanup.database import CleanupDatabase
        cursor = MagicMock()
        cursor.fetchone.side_effect = [
            {'id': 'r', 'claimed_by': 'a', 'status': 'interrupted', 'work': {'directory': r'D:\MayQuet'}}, None]
        db = CleanupDatabase(Mock())

        @contextmanager
        def transaction():
            yield cursor
        db.transaction = transaction
        entry = {'id': 'e', 'path': r'D:\MayQuet\a.pdf', 'status': 'deleted', 'reason': None}
        result = db.agent_results('a', 'r', [entry], True, lambda *_: True)
        self.assertEqual(result, {'accepted': ['e'], 'complete': True})
        inserts = [call for call in cursor.execute.call_args_list if 'INSERT INTO cleanup_log' in call.args[0]]
        self.assertEqual(len(inserts), 1)


class PathPolicyTests(TestCase):
    def test_redirected_personal_and_system_folders_are_blocked(self):
        from src.cleanup.policy import windows_directory
        for path in (r'C:\Users\HCC\OneDrive', r'C:\Users\HCC\OneDrive\Documents',
                     r'C:\Users\HCC\OneDrive - UBND\Desktop', r'D:\OneDrive', r'D:\OneDrive\Documents',
                     r'C:\Windows.old\Users', r'C:\$Recycle.Bin', r'C:\System Volume Information',
                     r'C:\Recovery', r'C:\Documents and Settings\HCC', r'C:\Users\HCC\.docker'):
            with self.subTest(path=path), self.assertRaises(ValueError):
                windows_directory(path)
        self.assertTrue(windows_directory(r'C:\Users\HCC\OneDrive\Documents\Scan')[1])
        self.assertFalse(windows_directory(r'D:\MayQuet')[1])

    def test_dots_inside_file_name_are_allowed(self):
        from src.cleanup.policy import form_key
        self.assertEqual(form_key('user_forms/s/Don..docx'), 'user_forms/s/Don..docx')

    def test_dot_segments_are_rejected(self):
        from src.cleanup.policy import form_key
        for key in ('user_forms/../documents/a.pdf', 'user_forms/./a.docx', 'user_forms/..'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                form_key(key)
