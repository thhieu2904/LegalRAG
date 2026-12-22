# App Windows: màn chờ và 2 tab mới

Người dùng duyệt ngày 22/12/2026. Nhánh: `feat/kiosk-idle-tabs`, tạo từ `origin/claude/project-thread-0cz3rl`, gốc `main` = `cee00e5`.

## Mục tiêu

- Đưa màn chờ đã duyệt trên demo (https://hcc-long-phu-kiosk-demo.vercel.app, mã nguồn `kiosk-demo/`) vào app thật.
- Thêm 2 tab để người dân tự mở xem mã QR thủ tục và video hướng dẫn.

## Đã chốt với người dùng

**App có 6 tab.** Bốn tab cũ giữ nguyên tên và thứ tự: Văn bản thường gặp, Cổng Dịch vụ công, Chat AI, Tra cứu hồ sơ. Hai tab mới nằm cuối:

- **Thủ tục niêm yết:** bảng 18 mã QR như demo, đứng yên. Chạm một mã thì mở link đó trong tab Cổng Dịch vụ công.
- **Video hướng dẫn:** danh sách video admin đã tải lên. Chạm để phát có tiếng, tua được, xem toàn màn hình được.

**Màn chờ**

- 2 phút không thao tác thì hỏi "Bạn còn đang sử dụng?", đếm ngược 20 giây. Admin chỉnh được cả hai số.
- Hết giờ thì xóa phiên: đăng nhập Cổng Dịch vụ công, chat, biểu mẫu đang điền.
- Chạy bảng QR → video → slide tính năng, có đồng hồ nhỏ "Tiếp theo: … · N giây".
- Chạm màn hình thì về tab đầu.
- Đang phát video ở tab Video hướng dẫn thì màn chờ không nhảy vào. Video dừng hoặc hết thì đếm lại từ đầu.

**Admin**

- Chọn thủ tục hiện mã QR; dán link thì mã tự sinh, không tải ảnh QR lên.
- Tải lên, đổi tên, xóa video.
- Bật/tắt, đổi thứ tự, đổi thời gian slide; chỉnh thời gian chờ và đếm ngược.
- Hai tab mới và màn chờ dùng chung một bộ dữ liệu.

## Không làm

- Không đổi 4 tab cũ, backend chat, biểu mẫu hay Docker.
- Không khóa máy ở chế độ kiosk của Windows, không tự mở app cùng Windows.
- Không cập nhật server khi người dùng chưa duyệt bản local.

## Cách làm đã cân nhắc

| Cách | Đánh đổi |
|---|---|
| **Dựa trên nhánh cũ, chỉnh theo demo (đã chọn)** | Có sẵn màn chờ trong app, trang admin và kho video. Phải build lại phần app và sửa giao diện |
| Nhúng thẳng demo tĩnh vào app | Nhanh, nhưng cài đặt và video chỉ nằm trong trình duyệt, admin không quản lý chung được |
| Viết lại từ đầu | Bỏ phí code đã có test |

## Quyết định kỹ thuật của Claude

- Hai tab là hai trang của `frontend`: `/niem-yet` và `/video-huong-dan`, không có header và menu web.
- Danh sách thủ tục chuyển lên cấp cấu hình chung, thay cho `hidden_procedures` nằm trong từng slide QR. Chưa server nào lưu cấu hình cũ nên không cần chuyển dữ liệu.
- Mặc định bật 18 thủ tục đầu trong 20, giống demo. Hai thủ tục tắt sẵn: "Từ chối nhận di sản", "Chuyển mục đích đất".
- Mọi video trong kho đều hiện ở tab Video hướng dẫn.
- App chỉ coi là đang xem khi thời gian phát thực sự tiến lên, để video bị treo không chặn màn chờ mãi.
- App chưa từng nhận được cấu hình hợp lệ thì tắt màn chờ. Nếu app mới gặp server cũ, bật mặc định sẽ xóa phiên rồi hiện trang lỗi.

## Tình trạng code cũ, đo ngày 22/12/2026

| Kiểm tra | Kết quả |
|---|---|
| `tsc -b` và ESLint trên các tệp màn chờ | PASS |
| `test:idle` / `test:portal` / `test:forms` | 5/5, 11/11, 32/32 |
| `admin-service/tests` | 35/35 (dùng DB và kho giả) |
| Build app và `PolicyTests` | **NOT RUN**: máy chưa có .NET SDK 10.0.302 |
| Chạy với Postgres và MinIO thật | **NOT RUN**: máy chưa có Docker |

## Khi lên server

Cập nhật web và admin-service trước, app sau. Chỉ làm khi người dùng duyệt.
