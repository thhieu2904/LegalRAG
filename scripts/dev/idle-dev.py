"""Chỉ dùng cho phát triển local. Cấu hình và video thử mất khi dừng tiến trình."""

import argparse
from datetime import datetime, timezone
from pathlib import Path
import secrets
import sys
from tempfile import TemporaryDirectory
from threading import Lock
from urllib.parse import urlsplit
from uuid import uuid4

from fastapi import FastAPI, HTTPException, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.middleware.trustedhost import TrustedHostMiddleware
from fastapi.responses import JSONResponse
from pydantic import BaseModel
import uvicorn

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'admin-service'))

from src.idle.database import IdleConflict  # noqa: E402
from src.idle.router import install_idle_screen, sniff_video  # noqa: E402


class MemoryDatabase:
    def __init__(self):
        self.lock = Lock()
        self.version = 0
        self.config = None
        self.updated = None
        self.videos = {}

    def get_config(self):
        with self.lock:
            return self.version, self.config, self.updated

    def save_config(self, version, config, video_ids):
        with self.lock:
            if version != self.version:
                raise IdleConflict('Cấu hình vừa thay đổi. Hãy tải lại trang.')
            if set(video_ids) - self.videos.keys():
                raise LookupError('Có slide dùng video đã bị xóa. Hãy chọn video khác.')
            self.version += 1
            self.config = config
            self.updated = datetime.now(timezone.utc)
            return self.version, self.updated

    def list_videos(self):
        with self.lock:
            return [row.copy() for row in reversed(self.videos.values())]

    def get_video(self, video_id):
        with self.lock:
            row = self.videos.get(video_id)
            return row.copy() if row else None

    def add_video(self, video):
        with self.lock:
            row = {**video, 'created_at': datetime.now(timezone.utc)}
            self.videos[row['id']] = row
            return row.copy()

    def rename_video(self, video_id, name):
        with self.lock:
            if video_id not in self.videos:
                return None
            self.videos[video_id]['name'] = name
            return self.videos[video_id].copy()

    def delete_video(self, video_id):
        with self.lock:
            if self.config and any(slide.get('video_id') == video_id for slide in self.config['slides']):
                raise IdleConflict('Hãy bỏ video khỏi slide và lưu trước khi xóa.')
            return self.videos.pop(video_id, None)


class TemporaryVideoStorage:
    def __init__(self, folder):
        self.folder = Path(folder)

    def upload(self, video_id, extension, content, content_type):
        filename = f'{video_id}.{extension}'
        (self.folder / filename).write_bytes(content)
        return filename

    def delete(self, file_path, video_id):
        self.local_file(video_id, file_path).unlink(missing_ok=True)

    def local_file(self, video_id, file_path):
        return self.folder / file_path


class Login(BaseModel):
    username: str
    password: str


def create_app(origin, password, folder, sample_video=False):
    app = FastAPI()
    db = MemoryDatabase()
    storage = TemporaryVideoStorage(folder)
    token = secrets.token_urlsafe(32)

    @app.middleware('http')
    async def restrict_dev_access(request: Request, call_next):
        if not request.client or request.client.host != '127.0.0.1':
            return JSONResponse({'detail': 'Chỉ dành cho máy phát triển.'}, status_code=403)
        if request.method not in ('GET', 'HEAD', 'OPTIONS') and request.headers.get('origin') != origin:
            return JSONResponse({'detail': 'Origin không phải frontend dev.'}, status_code=403)
        if request.url.path.startswith('/admin/') and request.method != 'OPTIONS':
            if request.headers.get('authorization') != f'Bearer {token}':
                return JSONResponse({'detail': 'Hãy đăng nhập phiên dev.'}, status_code=401)
        return await call_next(request)

    @app.post('/auth/login')
    def login(body: Login):
        if body.username != 'idle-dev' or body.password != password:
            raise HTTPException(401, 'Sai tài khoản hoặc mật khẩu dev.')
        return {'access_token': token, 'token_type': 'bearer', 'expires_in': 8 * 3600}

    app.add_middleware(CORSMiddleware, allow_origins=[origin],
                       allow_methods=['GET', 'POST', 'PUT', 'PATCH', 'DELETE'], allow_headers=['Authorization', 'Content-Type'])
    app.add_middleware(TrustedHostMiddleware, allowed_hosts=['127.0.0.1'])
    install_idle_screen(app, db=db, storage=storage)

    if sample_video:
        content = (ROOT / 'kiosk-demo/assets/demo/huong-dan-mau.webm').read_bytes()
        video_id = str(uuid4())
        content_type = sniff_video(content)
        if content_type != 'video/webm':
            raise ValueError('Tệp video mẫu không phải WebM.')
        file_path = storage.upload(video_id, 'webm', content, content_type)
        db.add_video({'id': video_id, 'name': 'Hướng dẫn mẫu', 'file_path': file_path,
                      'size': len(content), 'content_type': content_type})
    return app


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--port', type=int, default=18001)
    parser.add_argument('--origin', default='http://localhost:3006')
    parser.add_argument('--sample-video', action='store_true')
    args = parser.parse_args()
    origin = urlsplit(args.origin)
    if (origin.scheme != 'http' or origin.hostname not in ('127.0.0.1', 'localhost') or not origin.port
            or args.origin != f'http://{origin.hostname}:{origin.port}'):
        parser.error('--origin cần là http://localhost:<port> hoặc http://127.0.0.1:<port>')
    password = secrets.token_urlsafe(15)
    print(f'Idle dev login: idle-dev / {password}', flush=True)
    with TemporaryDirectory(prefix='legalrag-idle-dev-') as folder:
        uvicorn.run(create_app(args.origin, password, folder, args.sample_video),
                    host='127.0.0.1', port=args.port, proxy_headers=False)


if __name__ == '__main__':
    main()
