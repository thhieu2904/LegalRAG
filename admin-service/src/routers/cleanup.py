import asyncio
import hmac
import logging
import os
from typing import Annotated, Literal
from uuid import UUID

from fastapi import APIRouter, Depends, Header, HTTPException, Query
from pydantic import BaseModel, Field

from ..cleanup.database import CleanupConflict, CleanupDatabase
from ..cleanup.policy import CLOCK_TIME, PAGE_SIZE, PREVIEW_LIMIT, contains_file, form_key, windows_directory
from ..cleanup.worker import CleanupWorker, FormStorage, PreviewUnavailable, StorageUnavailable


logger = logging.getLogger(__name__)
Block = Literal['forms', 'external', 'chat']
FormSort = Literal['name', 'session', 'size', 'last_modified']
Key = Annotated[str, Field(min_length=1, max_length=1024)]
Page = Annotated[int, Query(ge=1, le=1_000_000)]


class SettingsUpdate(BaseModel):
    version: int = Field(ge=1)
    enabled: bool
    times: list[str] = Field(max_length=1440)
    directory: str | None = Field(default=None, max_length=1024)
    include_subdirectories: bool = False


class FormDeletion(BaseModel):
    keys: list[Key] = Field(min_length=1, max_length=200)


class Validation(BaseModel):
    version: int = Field(ge=1)
    state: Literal['valid', 'invalid']
    file_count: int | None = Field(default=None, ge=0)
    reason: str | None = Field(default=None, max_length=500)


class AgentPoll(BaseModel):
    agent_id: UUID
    validation: Validation | None = None


class AgentEntry(BaseModel):
    id: UUID
    path: Key
    status: Literal['deleted', 'skipped', 'error']
    reason: str | None = Field(default=None, max_length=500)


class AgentResults(BaseModel):
    agent_id: UUID
    entries: list[AgentEntry] = Field(max_length=200)
    complete: bool = False


def validate_key(key):
    try:
        return form_key(key)
    except ValueError as error:
        raise HTTPException(422, str(error)) from error


def install_cleanup(app, connect, storage_url, form_url):
    db = CleanupDatabase(connect)
    storage = FormStorage(storage_url, form_url)
    worker = CleanupWorker(db, storage)
    agent_key = os.getenv('CLEANUP_AGENT_KEY', '').strip()

    def ready():
        if not worker.ready:
            raise HTTPException(503, 'Tính năng dọn dữ liệu chưa sẵn sàng.')

    def require_agent_key(key: Annotated[str | None, Header(alias='X-Cleanup-Agent-Key')] = None):
        if not agent_key:
            raise HTTPException(503, 'API app dọn thư mục chưa được bật.')
        if not key or not hmac.compare_digest(key.encode(), agent_key.encode()):
            raise HTTPException(401, 'Mã kết nối không hợp lệ.')

    async def loop():
        while not worker.stopping.is_set():
            try:
                await asyncio.to_thread(worker.tick)
            except Exception as error:
                logger.error('Cleanup scheduler failed (%s)', type(error).__name__)
            await asyncio.sleep(2)

    task = None

    @app.on_event('startup')
    async def start_cleanup():
        nonlocal task
        worker.stopping.clear()
        # Postgres may still be starting after a reboot. The loop retries.
        await asyncio.to_thread(worker.initialize)
        task = asyncio.create_task(loop())

    @app.on_event('shutdown')
    async def stop_cleanup():
        worker.stopping.set()
        if task is not None:
            await task

    router = APIRouter(prefix='/admin/cleanup', dependencies=[Depends(ready)])
    agent = APIRouter(prefix='/cleanup-agent', dependencies=[Depends(require_agent_key), Depends(ready)])

    @router.get('/settings')
    def get_settings():
        return db.settings()

    @router.get('/settings/{block}')
    def get_block_settings(block: Block):
        return db.settings()['settings'][block]

    @router.put('/settings/{block}')
    def update_settings(block: Block, body: SettingsUpdate):
        if any(not CLOCK_TIME.fullmatch(value) for value in body.times) or body.enabled and not body.times:
            raise HTTPException(422, 'Chọn ít nhất một giờ hợp lệ khi bật lịch.')
        directory, cloud = None, False
        if block == 'external':
            try:
                directory, cloud = windows_directory(body.directory or '')
            except ValueError as error:
                raise HTTPException(422, str(error)) from error
        try:
            settings = db.update_settings(block, body.enabled, sorted(set(body.times)), directory,
                                          block == 'external' and body.include_subdirectories, body.version)
        except CleanupConflict as error:
            raise HTTPException(409, str(error)) from error
        return {'settings': settings, 'onedrive': cloud}

    def list_storage(prefix=None):
        try:
            return storage.list_forms(prefix) if prefix else storage.list_forms()
        except StorageUnavailable as error:
            raise HTTPException(502, str(error)) from error

    @router.get('/forms')
    def list_forms(page: Page = 1, search: Annotated[str, Query(max_length=250)] = '', sort: FormSort = 'last_modified',
                   order: Literal['asc', 'desc'] = 'desc'):
        term = search.strip().casefold()
        files = [row for row in list_storage() if term in row['name'].casefold()
                 or term in (row['session'] or '').casefold()]

        def sort_value(row):
            value = row[sort]
            if sort in ('name', 'session'):
                return (value or '').casefold(), row['path']
            if sort == 'size':
                return value, row['path']
            return value.timestamp() if value else float('-inf'), row['path']

        files.sort(key=sort_value, reverse=order == 'desc')
        offset = (page - 1) * PAGE_SIZE
        return {'items': files[offset:offset + PAGE_SIZE], 'total': len(files), 'page': page, 'page_size': PAGE_SIZE}

    @router.get('/forms/preview')
    def preview_form(key: Annotated[str, Query(min_length=1, max_length=1024)]):
        key = validate_key(key)
        if not key.lower().endswith('.docx'):
            raise HTTPException(415, 'Không xem trước được.')
        item = next((row for row in list_storage(key) if row['path'] == key), None)
        if item is None:
            raise HTTPException(404, 'Không tìm thấy tệp.')
        if item['size'] > PREVIEW_LIMIT:
            raise HTTPException(413, 'Không xem trước được. Tệp lớn hơn 10 MB.')
        try:
            return {'html': storage.preview(key)}
        except PreviewUnavailable as error:
            raise HTTPException(422, str(error)) from error

    @router.post('/forms/delete', status_code=202)
    def delete_forms(body: FormDeletion):
        keys = list(dict.fromkeys(validate_key(key) for key in body.keys))
        return {'id': db.enqueue('forms', keys=keys)}

    @router.post('/run/{block}', status_code=202)
    def run_cleanup(block: Block):
        # Form-wide deletion is available only as a schedule. The UI's manual
        # form controls always send the explicit selection.
        if block == 'forms':
            raise HTTPException(422, 'Hãy chọn tệp cần xóa.')
        try:
            return {'id': db.enqueue(block)}
        except CleanupConflict as error:
            raise HTTPException(409, str(error)) from error

    @router.get('/runs/{run_id}')
    def run_status(run_id: UUID):
        run = db.run(str(run_id))
        if not run:
            raise HTTPException(404, 'Không tìm thấy lượt dọn.')
        return run

    @router.get('/logs')
    def get_logs(block: Block, page: Page = 1):
        return db.logs(block, page)

    @router.get('/chat')
    def chat_counts():
        return db.chat_counts()

    @agent.post('/poll')
    def poll(body: AgentPoll):
        validation = body.validation.model_dump() if body.validation else None
        return db.poll_agent(str(body.agent_id), validation)

    @agent.post('/runs/{run_id}/results')
    def send_results(run_id: UUID, body: AgentResults):
        try:
            entries = [item.model_dump(mode='json') for item in body.entries]
            result = db.agent_results(str(body.agent_id), str(run_id), entries, body.complete, contains_file)
        except ValueError as error:
            raise HTTPException(422, str(error)) from error
        except CleanupConflict as error:
            raise HTTPException(409, str(error)) from error
        if result is None:
            raise HTTPException(404, 'Không tìm thấy lượt của app này.')
        return result

    app.include_router(router)
    app.include_router(agent)
