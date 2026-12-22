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

## Màn chờ và hai tab kiosk

- Admin đăng nhập để quản lý cấu hình qua `GET/PUT /admin/idle-screen/config`. PUT gửi kèm `version` và trả 409 nếu người khác vừa lưu. Cấu hình gồm thời gian chờ, slide và danh sách thủ tục dùng chung.
- `procedures: null` dùng 18 mục đầu của danh mục mặc định. Danh sách đã lưu áp dụng cho màn chờ và tab Thủ tục niêm yết. Tối đa 200 mục, tên tối đa 160 ký tự, URL HTTPS có tên miền, gồm bốn nhóm Hộ tịch, Chứng thực, Kinh doanh và Đất đai.
- Kho video dùng `GET/POST /admin/idle-screen/videos` và `PATCH/DELETE /admin/idle-screen/videos/{id}`. Video MP4/WebM tối đa 100 MB, lưu MinIO qua storage-service ở `idle_videos/{id}/`. Chỉ xóa được video sau khi đã gỡ khỏi các slide và lưu cấu hình.
- Kiosk đọc `GET /idle-screen/config` và `GET /idle-screen/videos` công khai. Danh sách video chỉ có `id`, `name` và `content_type`. `GET /idle-screen/videos/{id}` dùng bản sao trong `IDLE_VIDEO_CACHE` và hỗ trợ Range.
- Bảng `idle_screen_settings` và `idle_videos` được tạo khi dùng lần đầu.

Máy phát triển có thể chạy riêng router bằng `scripts/dev/idle-dev.py`. Xem [cách chạy cùng frontend và app Windows](../desktop-app/README.md#thử-màn-chờ-và-hai-tab-mới-trên-máy-phát-triển).
