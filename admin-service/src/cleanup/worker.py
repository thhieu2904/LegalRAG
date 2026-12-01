import logging
from datetime import datetime, timezone
from threading import Event

import httpx

from .policy import PREFIX, form_key, schedule_slot


logger = logging.getLogger(__name__)


class StorageUnavailable(Exception):
    pass


class PreviewUnavailable(Exception):
    pass


class FormStorage:
    def __init__(self, storage_url, form_url):
        self.storage_url = storage_url
        self.form_url = form_url

    def list_forms(self, prefix=PREFIX):
        try:
            response = httpx.get(f'{self.storage_url}/list', params={'prefix': prefix}, timeout=8)
            response.raise_for_status()
            data = response.json()
            if data['success'] is not True or not isinstance(data['files'], list):
                raise ValueError
            files = []
            for item in data['files']:
                path = item['name']
                if not isinstance(path, str) or not path.startswith(PREFIX):
                    continue
                parts = path[len(PREFIX):].split('/')
                modified = item.get('last_modified')
                if modified is not None:
                    modified = datetime.fromisoformat(modified)
                    modified = modified if modified.tzinfo else modified.replace(tzinfo=timezone.utc)
                files.append({'path': path, 'name': parts[-1], 'session': parts[0] if len(parts) == 2 else None,
                              'size': item['size'], 'last_modified': modified})
            return files
        except (httpx.HTTPError, KeyError, TypeError, ValueError) as error:
            raise StorageUnavailable('Không kết nối được kho biểu mẫu. Hãy thử lại.') from error

    def delete(self, key):
        form_key(key)
        try:
            response = httpx.delete(f'{self.storage_url}/delete', params={'file_path': key}, timeout=8)
            response.raise_for_status()
            if response.json()['success'] is not True:
                raise ValueError
        except (httpx.HTTPError, KeyError, TypeError, ValueError) as error:
            raise StorageUnavailable('Kho biểu mẫu không xác nhận đã xóa tệp.') from error

    def preview(self, key):
        form_key(key)
        try:
            response = httpx.post(f'{self.form_url}/render', json={'template_path': key}, timeout=12)
            response.raise_for_status()
            data = response.json()
            if data['success'] is not True or not isinstance(data['html_content'], str):
                raise ValueError
            return data['html_content']
        except (httpx.HTTPError, KeyError, TypeError, ValueError) as error:
            raise PreviewUnavailable('Không xem trước được.') from error


def enqueue_schedules(db, now):
    new_runs = []
    for settings in db.enabled_settings():
        slot = schedule_slot(settings['times'], now, settings['updated_at'])
        if slot:
            run_id = db.enqueue(settings['block'], slot=slot, version=settings['version'])
            if run_id:
                new_runs.append(run_id)
    return new_runs


def reconcile_forms(db, storage):
    entries = db.interrupted_forms()
    if not entries:
        return
    try:
        remaining = {item['path'] for item in storage.list_forms()}
    except StorageUnavailable:
        return
    for entry in entries:
        if entry['path'] in remaining:
            db.finish_form(entry['id'], 'error', 'Tiến trình đã dừng trước khi xác nhận xóa. Tệp vẫn còn.')
        else:
            db.finish_form(entry['id'], 'deleted', 'Đã đối chiếu khi khởi động lại.')


class CleanupWorker:
    def __init__(self, db, storage):
        self.db = db
        self.storage = storage
        self.ready = False
        self.stopping = Event()
        self.last_retention = None

    def initialize(self):
        try:
            self.db.initialize()
        except Exception as error:
            logger.error('Cleanup disabled: schema initialization failed (%s)', type(error).__name__)
            return False
        self.ready = True
        return True

    def clear_forms(self, run):
        run_id = run['id']
        keys = run['work'].get('keys')
        if keys is None:
            keys = [item['path'] for item in self.storage.list_forms()]
        summary = {'deleted': 0, 'error': 0}
        for key in keys:
            if self.stopping.is_set():
                return
            entry_id = self.db.begin_form(run_id, key)
            try:
                form_key(key)
                self.storage.delete(key)
                if any(item['path'] == key for item in self.storage.list_forms(key)):
                    raise StorageUnavailable('Tệp vẫn còn trong kho sau yêu cầu xóa.')
                self.db.finish_form(entry_id, 'deleted')
                summary['deleted'] += 1
            except (ValueError, StorageUnavailable) as error:
                self.db.finish_form(entry_id, 'error', str(error))
                summary['error'] += 1
        self.db.finish_run(run_id, 'failed' if summary['error'] else 'done', summary)

    def tick(self):
        if self.stopping.is_set() or not self.ready and not self.initialize():
            return
        with self.db.leader() as leader:
            if not leader:
                return
            reconcile_forms(self.db, self.storage)
            self.db.finish_interrupted()
            now = datetime.now(timezone.utc)
            if self.last_retention != now.date():
                self.db.retain_logs()
                self.last_retention = now.date()
            enqueue_schedules(self.db, now)
            while not self.stopping.is_set():
                run = self.db.claim_internal()
                if run is None:
                    break
                try:
                    if run['block'] == 'forms':
                        self.clear_forms(run)
                    else:
                        self.db.clear_chat(run['id'])
                except StorageUnavailable:
                    # Only the initial listing raises this. Keep the slot until storage answers.
                    self.db.postpone(run['id'], 'Chưa kết nối được kho biểu mẫu. Sẽ tự thử lại.')
                    break
                except Exception as error:
                    logger.error('Cleanup run %s interrupted (%s)', run['id'], type(error).__name__)
                    # The next lock holder reconciles a committed "deleting" entry before updating the run.
                    break
