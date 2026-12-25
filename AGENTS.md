# LegalRAG: hướng dẫn cho agent

## Thư mục chính

- `frontend/`: React, Chat AI và điền biểu mẫu. `?desktop=1` bật giao diện dành cho app Windows.
- `desktop-app/`: app Windows "Trung tâm HCC Long Phú" (C# WinForms, WebView2).
- `hcc-portal/`: trang các thủ tục thường gặp.
- `*-service/`: các dịch vụ backend; `docker-compose.yml`, `prod/`: triển khai.

## Đọc trước khi làm

- App Windows: `docs/planning/HCC_DESKTOP_APP_HANDOFF.md` và `desktop-app/README.md`. Bản nhẹ không Docker: `docs/hcc-lite/README.md`.
- Server: `docs/operations.local/SERVER_CONNECTION.md`. Thư mục này bị gitignore, chỉ có trên máy phát triển; worktree và clone mới không có.
- Xem văn bản tham khảo PDF trong app: `docs/operations.local/HCC_REFERENCE_PDF_HANDOFF.md`.

## Quy tắc

- Làm và kiểm thử local trước. Không cập nhật server khi người dùng chưa duyệt.
- Không `git add .` hoặc `git add -A`; chỉ add đúng tệp thuộc việc đang làm.
- Không commit `.env`, khóa, mật khẩu, ảnh hoặc số căn cước thật, IP hoặc tài khoản server.
