# Admin Service

Document management and ingestion orchestrator.

## Pipeline

1. Upload file to storage
2. Extract and chunk text
3. Embed chunks
4. Index vectors
5. Save metadata to database

## API

- `POST /upload` - Upload document
- `GET /documents` - List documents
- `DELETE /documents/{id}` - Delete document

## Màn chờ kiosk

- `GET/PUT /admin/idle-screen/config` (cần đăng nhập): bật/tắt, `idle_minutes`, `ask_seconds`, danh sách slide. PUT gửi kèm `version`, trả 409 nếu người khác vừa lưu.
- `GET/POST /admin/idle-screen/videos`, `PATCH/DELETE /admin/idle-screen/videos/{id}`: video MP4/WebM tối đa 100 MB, lưu MinIO qua storage-service ở `idle_videos/{id}/`. Không xóa được video đang dùng trong slide đã lưu.
- Công khai cho kiosk: `GET /idle-screen/config`, `GET /idle-screen/videos/{id}` (bản sao cục bộ trong `IDLE_VIDEO_CACHE`, hỗ trợ Range).
- Bảng `idle_screen_settings`, `idle_videos` tự tạo khi dùng lần đầu.
