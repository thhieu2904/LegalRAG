import logging
from pathlib import PurePath
from typing import Annotated
from uuid import UUID, uuid4

from fastapi import APIRouter, File, Form, HTTPException, UploadFile
from fastapi.responses import FileResponse

from .database import IdleConflict, IdleDatabase
from .models import DEFAULT_CONFIG, MAX_VIDEO_BYTES, VIDEO_TYPES, ConfigUpdate, IdleConfig, VideoRename
from .storage import StorageUnavailable, VideoStorage

logger = logging.getLogger(__name__)


def sniff_video(head: bytes):
    """Content type from the file's first bytes. The browser's declared type is not trusted."""
    if head[4:8] == b'ftyp':
        return 'video/mp4'
    if head[:4] == b'\x1a\x45\xdf\xa3':
        return 'video/webm'
    return None


def install_idle_screen(app, connect=None, storage_url=None, *, db=None, storage=None):
    db = db or IdleDatabase(connect)
    storage = storage or VideoStorage(storage_url)

    def unavailable(error):
        logger.error('Idle screen storage failed (%s)', type(error).__name__)
        return HTTPException(503, 'Chưa kết nối được cơ sở dữ liệu màn chờ.')

    def current():
        try:
            version, config, updated_at = db.get_config()
        except Exception as error:
            raise unavailable(error) from error
        model = IdleConfig.model_validate(config) if config else DEFAULT_CONFIG
        return {'version': version, 'updated_at': updated_at, 'config': model.model_dump(mode='json')}

    admin = APIRouter(prefix='/admin/idle-screen', tags=['idle-screen'])
    public = APIRouter(prefix='/idle-screen', tags=['idle-screen'])

    @admin.get('/config')
    def get_config():
        return current()

    @admin.put('/config')
    def save_config(body: ConfigUpdate):
        config = body.config.model_dump(mode='json')
        try:
            version, updated_at = db.save_config(body.version, config, sorted(body.config.video_ids()))
        except IdleConflict as error:
            raise HTTPException(409, str(error)) from error
        except LookupError as error:
            raise HTTPException(422, str(error)) from error
        return {'version': version, 'updated_at': updated_at, 'config': config}

    @admin.get('/videos')
    def list_videos():
        return {'items': db.list_videos()}

    @admin.post('/videos', status_code=201)
    def upload_video(file: Annotated[UploadFile, File()], name: Annotated[str | None, Form(max_length=120)] = None):
        content = file.file.read(MAX_VIDEO_BYTES + 1)
        if len(content) > MAX_VIDEO_BYTES:
            raise HTTPException(413, 'Video lớn hơn 100 MB. Hãy nén hoặc cắt ngắn video.')
        content_type = sniff_video(content[:16])
        if not content or content_type is None:
            raise HTTPException(415, 'Chỉ nhận video MP4 hoặc WebM.')
        title = (name or '').strip() or PurePath(file.filename or 'Video').stem[:120] or 'Video'
        video_id = str(uuid4())
        try:
            file_path = storage.upload(video_id, VIDEO_TYPES[content_type], content, content_type)
        except StorageUnavailable as error:
            raise HTTPException(502, str(error)) from error
        try:
            return db.add_video({'id': video_id, 'name': title, 'file_path': file_path,
                                 'size': len(content), 'content_type': content_type})
        except Exception:
            storage.delete(file_path, video_id)
            raise

    @admin.patch('/videos/{video_id}')
    def rename_video(video_id: UUID, body: VideoRename):
        video = db.rename_video(str(video_id), body.name)
        if video is None:
            raise HTTPException(404, 'Không tìm thấy video.')
        return video

    @admin.delete('/videos/{video_id}')
    def delete_video(video_id: UUID):
        try:
            video = db.delete_video(str(video_id))
        except IdleConflict as error:
            raise HTTPException(409, str(error)) from error
        if video is None:
            raise HTTPException(404, 'Không tìm thấy video.')
        storage.delete(video['file_path'], video['id'])
        return {'deleted': video['id']}

    # Public: the kiosk app and the idle page read these without an admin login.
    # They expose only what the idle screen already shows on the public display.
    @public.get('/config')
    def public_config():
        return current()

    @public.get('/videos')
    def public_videos():
        try:
            videos = db.list_videos()
        except Exception as error:
            raise unavailable(error) from error
        return {'items': [{key: video[key] for key in ('id', 'name', 'content_type')} for video in videos]}

    @public.get('/videos/{video_id}')
    def play_video(video_id: UUID):
        try:
            video = db.get_video(str(video_id))
        except Exception as error:
            raise unavailable(error) from error
        if video is None:
            raise HTTPException(404, 'Không tìm thấy video.')
        try:
            path = storage.local_file(video['id'], video['file_path'])
        except StorageUnavailable as error:
            raise HTTPException(502, str(error)) from error
        # Video ids never change content, so the kiosk can cache them.
        return FileResponse(path, media_type=video['content_type'],
                            headers={'Cache-Control': 'public, max-age=31536000, immutable'})

    app.include_router(admin)
    app.include_router(public)
