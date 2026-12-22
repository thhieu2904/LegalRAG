import importlib
import os
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from unittest import TestCase
from unittest.mock import MagicMock

import httpx
from fastapi import FastAPI
from fastapi.testclient import TestClient

for name in ('psycopg2', 'psycopg2.extras', 'jose', 'bcrypt', 'docx', 'docx.oxml', 'docx.oxml.ns'):
    try:
        importlib.import_module(name)
    except ModuleNotFoundError:
        sys.modules[name] = MagicMock()
for name in ('JWT_SECRET_KEY', 'ADMIN_USERNAME', 'ADMIN_PASSWORD'):
    os.environ.setdefault(name, 'qa-test')

from src.idle.database import IdleConflict  # noqa: E402
from src.idle.router import install_idle_screen  # noqa: E402
from src.idle.storage import VideoStorage  # noqa: E402

MP4 = b'\x00\x00\x00\x18ftypmp42' + b'\x00' * 64
WEBM = b'\x1a\x45\xdf\xa3' + b'\x00' * 64
NOW = datetime(2026, 12, 9, tzinfo=timezone.utc)


class FakeDb:
    """Same contract as IdleDatabase, in memory."""

    def __init__(self):
        self.version, self.config, self.videos = 0, None, {}

    def get_config(self):
        return self.version, self.config, NOW if self.config else None

    def save_config(self, version, config, video_ids=()):
        if set(video_ids) - set(self.videos):
            raise LookupError('missing video')
        if version != self.version:
            raise IdleConflict('changed')
        self.version, self.config = self.version + 1, config
        return self.version, NOW

    def list_videos(self):
        return [{k: v for k, v in row.items() if k != 'file_path'} for row in self.videos.values()]

    def get_video(self, video_id):
        return self.videos.get(video_id)

    def add_video(self, video):
        self.videos[video['id']] = {**video, 'created_at': NOW}
        return {k: v for k, v in self.videos[video['id']].items() if k != 'file_path'}

    def rename_video(self, video_id, name):
        if video_id not in self.videos:
            return None
        self.videos[video_id]['name'] = name
        return self.videos[video_id]

    def delete_video(self, video_id):
        used = self.config and any(s.get('video_id') == video_id for s in self.config['slides'])
        if used:
            raise IdleConflict('in use')
        return self.videos.pop(video_id, None)


class FakeStorageService:
    """Stand-in with storage-service's real routes (/upload, /download, /delete)."""

    def __init__(self):
        self.files, self.downloads = {}, 0

    def __call__(self, request):
        if request.method == 'POST' and request.url.path == '/upload':
            body = request.read()
            path = f"{request.url.params['folder']}/video.{'mp4' if b'ftyp' in body else 'webm'}"
            self.files[path] = MP4 if b'ftyp' in body else WEBM
            return httpx.Response(201, json={'file_path': path})
        if request.method == 'GET' and request.url.path == '/download':
            self.downloads += 1
            path = request.url.params['file_path']
            return httpx.Response(200, content=self.files[path]) if path in self.files else httpx.Response(404)
        if request.method == 'DELETE' and request.url.path == '/delete':
            self.files.pop(request.url.params['file_path'], None)
            return httpx.Response(200, json={'success': True})
        return httpx.Response(404)


def video_slide(video_id, slide_id='v1'):
    return {'id': slide_id, 'kind': 'video', 'title': 'Hướng dẫn', 'video_id': video_id}


class IdleScreenApiTests(TestCase):
    def setUp(self):
        self.cache = tempfile.TemporaryDirectory()
        self.addCleanup(self.cache.cleanup)
        self.db, self.remote = FakeDb(), FakeStorageService()
        storage = VideoStorage('http://storage', self.cache.name,
                               lambda: httpx.Client(transport=httpx.MockTransport(self.remote)))
        app = FastAPI()
        install_idle_screen(app, db=self.db, storage=storage)
        self.client = TestClient(app)

    def upload(self, content=MP4, filename='Hướng dẫn nộp hồ sơ.mp4'):
        return self.client.post('/admin/idle-screen/videos', files={'file': (filename, content, 'video/mp4')})

    def save(self, slides, version=None, **extra):
        version = self.db.version if version is None else version
        return self.client.put('/admin/idle-screen/config',
                               json={'version': version, 'config': {'idle_minutes': 3, 'slides': slides, **extra}})

    def test_default_config_until_first_save(self):
        body = self.client.get('/idle-screen/config').json()
        self.assertEqual(body['version'], 0)
        self.assertEqual(body['config']['idle_minutes'], 2)
        self.assertEqual(body['config']['ask_seconds'], 20)
        self.assertEqual([s['kind'] for s in body['config']['slides']], ['qr', 'video', 'feature', 'feature', 'feature'])
        slides = body['config']['slides']
        self.assertIsNone(body['config']['procedures'])
        self.assertNotIn('hidden_procedures', slides[0])
        self.assertEqual(slides[0]['seconds'], 30)
        self.assertIsNone(slides[1]['video_id'])
        self.assertEqual([(s['image'], s['seconds']) for s in slides[2:]],
                         [('chat', 12), ('portal', 12), ('portal-full', 12)])

    def test_save_then_kiosk_reads_new_config(self):
        response = self.save([{'id': 'qr', 'kind': 'qr', 'title': 'Bảng QR', 'seconds': 15}])
        self.assertEqual(response.status_code, 200, response.text)
        body = self.client.get('/idle-screen/config').json()
        self.assertEqual((body['version'], body['config']['idle_minutes']), (1, 3))
        self.assertEqual(body['config']['slides'][0]['seconds'], 15)

    def test_stale_version_is_rejected(self):
        self.assertEqual(self.save([]).status_code, 200)
        self.assertEqual(self.save([], version=0).status_code, 409)

    def test_invalid_config_is_rejected(self):
        bad = [
            {'idle_minutes': 0}, {'idle_minutes': 121}, {'ask_seconds': 5},
            {'slides': [{'id': 'a', 'kind': 'qr', 'title': 'x'}, {'id': 'a', 'kind': 'qr', 'title': 'y'}]},
            {'slides': [{'id': 'a', 'kind': 'qr', 'title': 'x', 'seconds': 2}]},
            {'slides': [{'id': 'a', 'kind': 'feature', 'title': 'x', 'tab_name': 'Khác'}]},
            {'slides': [{'id': 'a b', 'kind': 'qr', 'title': 'x'}]},
            {'slides': [{'id': 'a', 'kind': 'slideshow', 'title': 'x'}]},
        ]
        for config in bad:
            with self.subTest(config=config):
                body = {'version': 0, 'config': {'slides': [], **config}}
                self.assertEqual(self.client.put('/admin/idle-screen/config', json=body).status_code, 422)

    def test_procedures_persist_and_validate(self):
        item = {'id': 'custom-1', 'name': '  Thủ tục thử  ', 'group': 'civil',
                'url': 'https://dichvucong.gov.vn/?formalityId=test', 'selected': True, 'custom': True}
        self.assertEqual(self.save([], procedures=[item]).status_code, 200)
        self.assertEqual(self.client.get('/idle-screen/config').json()['config']['procedures'],
                         [{**item, 'name': 'Thủ tục thử'}])
        self.assertEqual(self.save([], procedures=[]).json()['config']['procedures'], [])
        invalid = [[item, item], [{**item, 'id': str(i)} for i in range(201)]]
        invalid.extend([[{**item, **change}] for change in (
            {'name': '  '}, {'name': 'x' * 161}, {'group': 'other'},
            {'url': 'http://example.org'}, {'url': 'https:///path'}, {'url': 'https://localhost/'},
            {'url': 'https://127.0.0.1/'}, {'url': 'https://user:pass@example.org/'},
            {'url': 'https://@example.org/'}, {'url': 'https://example.org:70000/'},
        )])
        for procedures in invalid:
            with self.subTest(procedures=str(procedures)[:220]):
                self.assertEqual(self.save([], procedures=procedures).status_code, 422)

    def test_public_video_list_only_exposes_playback_metadata(self):
        self.assertEqual(self.client.get('/idle-screen/videos').json(), {'items': []})
        video = self.upload().json()
        self.assertEqual(self.client.get('/idle-screen/videos').json(), {
            'items': [{key: video[key] for key in ('id', 'name', 'content_type')}],
        })

    def test_upload_play_and_delete_video(self):
        response = self.upload()
        self.assertEqual(response.status_code, 201, response.text)
        video = response.json()
        self.assertEqual((video['name'], video['content_type']), ('Hướng dẫn nộp hồ sơ', 'video/mp4'))
        self.assertEqual(list(self.remote.files), [f"idle_videos/{video['id']}/video.mp4"])

        played = self.client.get(f"/idle-screen/videos/{video['id']}")
        self.assertEqual((played.status_code, played.headers['content-type'], played.content), (200, 'video/mp4', MP4))
        ranged = self.client.get(f"/idle-screen/videos/{video['id']}", headers={'Range': 'bytes=4-7'})
        self.assertEqual((ranged.status_code, ranged.content), (206, b'ftyp'))
        self.assertEqual(self.remote.downloads, 1, 'second view must come from the local copy')

        self.assertEqual(self.client.delete(f"/admin/idle-screen/videos/{video['id']}").status_code, 200)
        self.assertEqual(self.remote.files, {})
        self.assertEqual(list(Path(self.cache.name).iterdir()), [])
        self.assertEqual(self.client.get(f"/idle-screen/videos/{video['id']}").status_code, 404)

    def test_video_used_by_a_slide_cannot_be_deleted(self):
        video = self.upload(WEBM, 'clip.webm').json()
        self.assertEqual(video['content_type'], 'video/webm')
        self.assertEqual(self.save([video_slide(video['id'])]).status_code, 200)
        self.assertEqual(self.client.delete(f"/admin/idle-screen/videos/{video['id']}").status_code, 409)
        self.assertEqual(len(self.remote.files), 1)

    def test_slide_cannot_use_a_missing_video(self):
        response = self.save([video_slide('11111111-1111-4111-8111-111111111111')])
        self.assertEqual(response.status_code, 422)

    def test_only_real_video_files_are_accepted(self):
        self.assertEqual(self.upload(b'%PDF-1.7 not a video', 'x.mp4').status_code, 415)
        self.assertEqual(self.upload(b'', 'x.mp4').status_code, 415)
        self.assertEqual(self.remote.files, {})

    def test_rename_video(self):
        video = self.upload().json()
        response = self.client.patch(f"/admin/idle-screen/videos/{video['id']}", json={'name': '  Video mới '})
        self.assertEqual(response.json()['name'], 'Video mới')
        self.assertEqual(self.client.patch(f"/admin/idle-screen/videos/{video['id']}", json={'name': '  '}).status_code, 422)


class IdleScreenAuthTests(TestCase):
    def test_admin_routes_need_login_and_kiosk_routes_do_not(self):
        from src import main
        client = TestClient(main.app)
        self.assertEqual(client.get('/admin/idle-screen/config').status_code, 401)
        self.assertEqual(client.post('/admin/idle-screen/videos').status_code, 401)
        # Public route is reached without a token: 200 with a database, 503 without one.
        self.assertIn(client.get('/idle-screen/config').status_code, (200, 503))
        self.assertIn(client.get('/idle-screen/videos').status_code, (200, 503))
