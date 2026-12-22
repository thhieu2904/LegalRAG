# Prompt cho Codex: bản demo "Màn chờ kiosk" trên Vercel

> Người dùng dán phần dưới đây cho Codex. Claude review báo cáo và `git diff` sau khi Codex xong.

---

## Mục tiêu

Làm một **web tĩnh demo** để anh phụ trách Trung tâm HCC xã Long Phú duyệt tính năng **màn chờ kiosk**, trước khi làm bản thật trong app Windows và server. Bản demo phải nhìn và chạy giống trải nghiệm thật. Mọi thứ chạy trong trình duyệt, không có backend.

Đặc tả gốc nằm trong tệp PowerPoint của người dùng, mình tóm lại ở dưới. Đợt này **chỉ làm bảng niêm yết QR**, chưa làm slide video hay slide giới thiệu tính năng.

## Đọc trước

- `AGENTS.md`, `hcc-portal/README.md`
- `hcc-portal/` (toàn bộ): web tĩnh đang chạy production trên Vercel, gồm 20 thủ tục trong `data/catalog.json`, logo, màu (`--brand: #b01d34`) và phông Be Vietnam Pro lưu sẵn.
- `desktop-app/MainForm.cs`: 4 tab của app Windows là `Văn bản thường gặp`, `Cổng Dịch vụ công`, `Chat AI`, `Tra cứu hồ sơ`, màu nhấn `Accent = (155, 30, 43)`, nền `(244, 246, 250)`.
- `frontend/src/layouts/AdminLayout/`, `frontend/src/components/layout/Sidebar/`, `frontend/src/pages/CleanupPage/`: giao diện Admin Panel thật, gồm 3 mục Tổng quan, Bộ thủ tục, Dọn dữ liệu.

## Phạm vi

Tạo thư mục mới **`kiosk-demo/`** ở gốc repo, cấu trúc giống `hcc-portal/`: HTML, CSS và JS thuần, ES module, không framework, `package.json` chỉ có script `dev`, `check`, `build`, `preview`, và `vercel.json` với output `dist`.

### 1. Màn hình kiosk (`/`)

- Mô phỏng cửa sổ app Windows: hàng 4 tab phía trên đúng tên, đúng màu, tab đang chọn tô màu nhấn. Toàn trang chiếm hết màn hình, không có khung cửa sổ Windows.
- **Tab 1 "Văn bản thường gặp"** hiện portal thật: lúc build, copy `hcc-portal/dist` vào `kiosk-demo/dist/portal/`, rồi nhúng `./portal/?desktop=1` bằng iframe cùng origin. Không sửa code `hcc-portal`.
- **3 tab còn lại**: giao diện mẫu tĩnh nhìn giống app thật, chỉ dùng dữ liệu giả. Không dùng ảnh chụp có dữ liệu người thật hay số CCCD. Tab Chat AI cần có ô nhập và vài tin nhắn mẫu, đủ để thấy phiên bị xóa sau khi vào màn chờ.
- **Phát hiện không chạm:** mọi thao tác chạm, chuột, bàn phím hay cuộn, **kể cả bên trong iframe portal**, đều đặt lại bộ đếm.
- Hết thời gian không chạm (mặc định 2 phút) thì hiện **hộp "Bạn còn đang sử dụng?"** với đồng hồ đếm ngược (mặc định 20 giây) và 2 nút:
  - "Tiếp tục sử dụng": đóng hộp, giữ nguyên mọi thứ.
  - "Kết thúc và xóa thông tin": xóa ngay, không chờ hết giờ.
- Hết đếm ngược hoặc bấm "Kết thúc" thì **xóa phiên**: về tab 1, nạp lại portal (mất ô tìm kiếm và bộ lọc), tab Chat AI quay về trạng thái ban đầu, rồi vào **màn chờ**.
- Lần đầu mở trang cũng hiện hộp này rồi mới vào màn chờ, đúng như đặc tả.
- Có nút nhỏ, kín đáo ở góc, ví dụ "Xem màn chờ ngay", để người duyệt không phải chờ 2 phút. Thêm tham số `?nhanh=1` để thời gian không chạm còn 15 giây và đếm ngược còn 5 giây.

### 2. Màn chờ: bảng niêm yết QR

- Toàn màn hình, nền sáng, header có logo và tên "Trung tâm Phục vụ hành chính công xã Long Phú", phong cách giống `hcc-portal`.
- Chỉ hiện **mã QR kèm tên thủ tục**, chia theo nhóm.
- **Bố cục mặc định "Chia theo nhóm":** 3 trang là Hộ tịch, Chứng thực, Kinh doanh và Đất đai (Kinh doanh và Đất đai gộp chung một trang). Mỗi trang hiện 20 giây (admin chỉnh được) rồi tự chuyển, chạy vòng. Có chấm hoặc thanh cho biết đang ở trang nào. Nhóm không còn thủ tục nào được chọn thì bỏ qua trang đó.
- **Bố cục "Một trang":** mọi thủ tục được chọn nằm trên một trang, không tự chuyển.
- Mỗi trang vừa khung hình ở 1366×768 và 1920×1080, không có thanh cuộn. Mã QR càng to càng tốt.
- Người dân **không tự chuyển trang được**. Chạm, bấm chuột hay gõ phím bất kỳ chỗ nào thì thoát màn chờ, vào thẳng tab 1 với phiên mới. Lần chạm để thoát không được mở link nào.

### 3. Admin demo (`/admin/`)

- Sidebar giống Admin Panel thật với 4 mục: Tổng quan, Bộ thủ tục, Dọn dữ liệu và **Màn chờ** (mới).
- **3 mục cũ** là giao diện mẫu tĩnh nhìn giống trang thật, dùng dữ liệu giả, các nút không làm gì. Ghi một dòng nhỏ "Giao diện mẫu, chức năng nằm ở bản thật".
- **Trang "Màn chờ" chỉnh được thật**, lưu vào `localStorage`. Mở hoặc tải lại `/` trên cùng trình duyệt là thấy thay đổi. Gồm:
  - Thời gian không chạm, tính bằng phút: mặc định 2, bước 0,5, tối thiểu 0,5.
  - Thời gian đếm ngược, tính bằng giây: mặc định 20.
  - Bố cục: "Chia theo nhóm" hoặc "Một trang". Kèm gợi ý: "Một trang 20 mã chỉ nên dùng khi màn hình từ 32 inch trở lên".
  - Thời gian mỗi trang, tính bằng giây: mặc định 20.
  - **Danh sách thủ tục:** mặc định cả 20 từ `catalog.json` đều được chọn. Admin tick hoặc bỏ tick từng thủ tục và thấy số đã chọn. Sửa được tên, nhóm và **link**. Thêm thủ tục mới bằng tên, nhóm và link, xóa được thủ tục tự thêm. **Mã QR tự sinh từ link**, không có chức năng tải ảnh QR lên. Link phải là `https://`. Link không thuộc `dichvucong.gov.vn` vẫn cho lưu nhưng hiện cảnh báo. Mỗi dòng có ô QR nhỏ để xem trước.
  - Nút "Xem trước màn chờ" mở màn chờ toàn màn hình với cấu hình đang sửa, kể cả khi chưa lưu.
  - Nút "Khôi phục mặc định".
- Admin demo không có đăng nhập.

### Mã QR

- Sinh QR ngay trên trang (canvas hoặc SVG). **Không gọi dịch vụ bên ngoài** và không tải thư viện từ CDN lúc chạy.
- Dùng một thư viện mã nguồn mở có tiếng, giấy phép MIT hoặc tương đương. Ví dụ: `qrcode-generator` của Kazuhiko Arase. Lưu bản phát hành cố định vào `kiosk-demo/vendor/`, giấy phép vào `kiosk-demo/assets/licenses/`.
- Nếu không tải được thư viện vì sandbox không có mạng thì **dừng lại và báo**, đừng tự viết bộ mã hóa QR.
- Mức sửa lỗi M. Có viền trắng (quiet zone) ít nhất 4 module.

## Không được đụng

- Không sửa gì trong `hcc-portal/`, `frontend/`, `desktop-app/`, các `*-service/`, `docker-compose.yml`, `prod/`. Chỉ được đọc.
- Không tạo nhánh, không commit, không tạo worktree, không deploy Vercel và không chạy lệnh `vercel`. Người dùng sẽ tự làm các bước này.
- Không ghi ra ngoài repo.
- Không đưa vào repo ảnh chụp có dữ liệu thật, số CCCD, IP, tài khoản hay khóa.
- Không cài dependency npm cho `kiosk-demo`. Ngoại lệ duy nhất là tệp thư viện QR lưu trong `vendor/`.

## Tiêu chí đạt

Kiểm tra bằng trình duyệt thật, chạy `npm run build` rồi `npm run preview` trong `kiosk-demo/`:

1. Mở `/`: hiện hộp đếm ngược, rồi vào màn chờ. Chạm một lần thì vào tab 1, thấy portal 20 thủ tục ở chế độ desktop.
2. Gõ tìm kiếm trong portal và nhập vài chữ ở tab Chat AI, rồi để yên. Với `?nhanh=1`: sau khoảng 15 giây hiện hộp đếm ngược 5 giây, hết giờ vào màn chờ. Chạm để quay lại thì ô tìm kiếm trống, chat về ban đầu, đang ở tab 1.
3. Gõ phím liên tục bên trong iframe portal lâu hơn thời gian chờ: hộp đếm ngược **không** hiện.
4. "Tiếp tục sử dụng" giữ nguyên nội dung vừa nhập. "Kết thúc và xóa thông tin" vào màn chờ ngay.
5. Màn chờ "Chia theo nhóm" chạy đúng 3 trang Hộ tịch (9), Chứng thực (5), Kinh doanh và Đất đai (6), tự chuyển theo thời gian đã đặt, không thanh cuộn ở 1366×768 và 1920×1080.
6. **Từng mã QR quét ra đúng link** của thủ tục đó. Chứng minh bằng cách chụp màn chờ ở 1920×1080 rồi giải mã bằng công cụ có sẵn, ví dụ pyzbar trong `docs/operations.local/form-qa-20261005/runtime`. Ghi kết quả từng thủ tục vào báo cáo: 20/20 khớp.
7. Trong `/admin/` "Màn chờ": bỏ tick 2 thủ tục, đổi thời gian mỗi trang thành 5 giây, sửa link một thủ tục, thêm một thủ tục mới. Mở lại `/`: màn chờ còn 18 + 1 mã, chuyển trang sau 5 giây, mã QR của thủ tục vừa sửa quét ra link mới. "Khôi phục mặc định" đưa về 20 thủ tục.
8. 3 mục admin cũ hiện giao diện mẫu, không lỗi console.
9. `npm run check` của `kiosk-demo` đạt. Lệnh này ít nhất kiểm tra cấu hình mặc định khớp 20 thủ tục trong `hcc-portal/data/catalog.json` và `dist/` không chứa `localhost`, `127.0.0.1` hay `/api/`. `hcc-portal` vẫn `npm run check` đạt và `git diff -- hcc-portal` rỗng.
10. Không lỗi console ở mọi màn.

## Báo cáo khi xong

- Danh sách tệp tạo mới.
- Thư viện QR dùng bản nào, lấy từ đâu, giấy phép gì.
- Kết quả từng tiêu chí: PASS, FAIL hoặc NOT RUN, kèm lý do. Kèm bảng giải mã 20 QR.
- Đường dẫn ảnh chụp màn hình: hộp đếm ngược, 3 trang màn chờ, trang admin "Màn chờ". Lưu trong `kiosk-demo/.qa/` và để thư mục này trong `.gitignore` của `kiosk-demo`.
- Lệnh người dùng cần chạy để deploy lên một **dự án Vercel mới**, tách riêng khỏi `tien-ich-hcc-long-phu`. Chỉ ghi lệnh ra, không tự chạy.
