import logging
import os
import tempfile
import threading
from pathlib import Path

import httpx

logger = logging.getLogger(__name__)


class StorageUnavailable(Exception):
    pass


class VideoStorage:
    """Keeps idle-screen videos in MinIO through storage-service, with a local copy for playback.

    The kiosk plays each video in a loop, so the admin service serves a cached file
    (with HTTP Range support) instead of fetching it from MinIO on every view.
    """

    def __init__(self, storage_url, cache_dir=None, client_factory=None):
        self.storage_url = storage_url.rstrip('/')
        self.cache_dir = Path(cache_dir or os.getenv('IDLE_VIDEO_CACHE', os.path.join(tempfile.gettempdir(), 'idle-videos')))
        self.client_factory = client_factory or (lambda: httpx.Client(timeout=120.0))
        self._locks: dict[str, threading.Lock] = {}
        self._locks_guard = threading.Lock()

    @staticmethod
    def path_for(video_id, extension):
        return f'idle_videos/{video_id}/video.{extension}'

    def upload(self, video_id, extension, content, content_type):
        folder, filename = self.path_for(video_id, extension).rsplit('/', 1)
        try:
            with self.client_factory() as client:
                response = client.post(f'{self.storage_url}/upload', params={'folder': folder},
                                       files={'file': (filename, content, content_type)})
        except httpx.HTTPError as error:
            raise StorageUnavailable('Không kết nối được kho lưu trữ.') from error
        if response.status_code != 201:
            raise StorageUnavailable(f'Kho lưu trữ từ chối tệp (HTTP {response.status_code}).')
        return response.json()['file_path']

    def delete(self, file_path, video_id):
        self._cached(video_id).unlink(missing_ok=True)
        try:
            with self.client_factory() as client:
                response = client.delete(f'{self.storage_url}/delete', params={'file_path': file_path})
            if response.status_code != 200:
                logger.warning('Idle video file was not deleted from storage (HTTP %s)', response.status_code)
        except httpx.HTTPError as error:
            logger.warning('Idle video file was not deleted from storage (%s)', type(error).__name__)

    def _cached(self, video_id):
        return self.cache_dir / video_id

    def _lock(self, video_id):
        with self._locks_guard:
            return self._locks.setdefault(video_id, threading.Lock())

    def local_file(self, video_id, file_path):
        """Path of a complete local copy, downloading it once."""
        target = self._cached(video_id)
        if target.is_file():
            return target
        with self._lock(video_id):
            if target.is_file():
                return target
            self.cache_dir.mkdir(parents=True, exist_ok=True)
            handle, partial = tempfile.mkstemp(dir=self.cache_dir, prefix=f'.{video_id}.')
            try:
                with os.fdopen(handle, 'wb') as out, self.client_factory() as client, \
                        client.stream('GET', f'{self.storage_url}/download', params={'file_path': file_path}) as response:
                    if response.status_code != 200:
                        raise StorageUnavailable(f'Không tải được video (HTTP {response.status_code}).')
                    for chunk in response.iter_bytes(1 << 20):
                        out.write(chunk)
                os.replace(partial, target)
            except httpx.HTTPError as error:
                raise StorageUnavailable('Không kết nối được kho lưu trữ.') from error
            finally:
                if os.path.exists(partial):
                    os.unlink(partial)
            return target
