from datetime import datetime, timezone
from unittest import TestCase
from unittest.mock import Mock


class CleanupSafetyTests(TestCase):
    def test_user_forms_boundary(self):
        from src.cleanup.policy import form_key
        for key in ('forms/a.docx', 'user_forms_backup/a.docx', 'user_forms/',
                    'user_forms/a/../b.docx', 'user_forms/a\\b.docx'):
            with self.subTest(key=key), self.assertRaises(ValueError):
                form_key(key)
        self.assertEqual(form_key('user_forms/Phiếu thử.txt'), 'user_forms/Phiếu thử.txt')

    def test_windows_directory_policy(self):
        from src.cleanup.policy import windows_directory
        for path in (r'\\host\share', 'C:\\', r'C:\Windows\Tasks', r'c:\PROGRAM FILES\App',
                     r'C:\Program Files (x86)\App', r'C:\ProgramData\App', r'C:\Users',
                     r'C:\Users\QA', r'C:\Users\QA\AppData\Temp', r'C:\Users\QA\Documents',
                     r'D:\LegalRAG\Docs', r'D:\LegalRAG-source\Docs', r'D:\LegalRAG-Desktop\Logs',
                     r'D:\test\.git\objects', r'D:\test\.ssh', r'D:\test\..\QA', r'D:\test\file:stream',
                     r'C:\Users\QA\AppData.\Temp', r'C:\PROGRA~1\App'):
            with self.subTest(path=path), self.assertRaises(ValueError):
                windows_directory(path)
        self.assertEqual(windows_directory(r'C:\Users\QA\Documents\Scans'),
                         (r'C:\Users\QA\Documents\Scans', False))
        self.assertTrue(windows_directory(r'C:\Users\QA\OneDrive - QA\Scans')[1])

    def test_schedule_utc_plus_seven_and_config_boundary(self):
        from src.cleanup.policy import schedule_slot
        now = datetime(2026, 11, 30, 17, 2, tzinfo=timezone.utc)
        slot = datetime(2026, 11, 30, 17, 1, tzinfo=timezone.utc)
        self.assertEqual(schedule_slot(['00:01', '23:59'], now, slot.replace(minute=0)), slot)
        self.assertIsNone(schedule_slot(['00:01', '23:59'], now, slot))

    def test_duplicate_slots_are_not_claimed_twice(self):
        from src.cleanup.worker import enqueue_schedules
        db = Mock()
        now = datetime(2026, 11, 30, 17, 2, tzinfo=timezone.utc)
        db.enabled_settings.return_value = [{'block': 'forms', 'times': ['00:01'],
                                             'updated_at': now.replace(minute=0), 'version': 1}]
        db.enqueue.side_effect = ['run-1', None]
        self.assertEqual(enqueue_schedules(db, now), ['run-1'])
        self.assertEqual(enqueue_schedules(db, now), [])
        self.assertEqual(db.enqueue.call_args_list[0], db.enqueue.call_args_list[1])

    def test_reconcile_interrupted_delete_never_retries_storage_delete(self):
        from src.cleanup.worker import reconcile_forms
        db = Mock()
        storage = Mock()
        db.interrupted_forms.return_value = [{'id': 'a', 'path': 'user_forms/s/gone.docx'},
                                             {'id': 'b', 'path': 'user_forms/s/stays.docx'}]
        storage.list_forms.return_value = [{'path': 'user_forms/s/stays.docx'}]
        reconcile_forms(db, storage)
        self.assertEqual([call.args[1] for call in db.finish_form.call_args_list], ['deleted', 'error'])
        storage.delete.assert_not_called()
