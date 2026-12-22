# Prompt cho Codex, vòng 2: màn chờ có nhiều slide và đồng hồ chuyển slide

> Người dùng dán phần dưới đây cho Codex. Claude review báo cáo và `git diff` sau khi Codex xong.

---

## Bối cảnh

Bạn đã làm `kiosk-demo/` ở vòng trước. Bản đó đang chạy trên Vercel. Sau vòng của bạn, Claude sửa thêm một lỗi bố cục trong `board.js`: chừa vài pixel để hàng QR không bị xuống dòng sớm. Lỗi này được ghi ở cuối `kiosk-demo/QA.md`. Giữ nguyên phần sửa đó.

Người dùng xem demo xong và yêu cầu 2 thay đổi:
1. Bảng QR hiện **18 thủ tục trên một trang**. Bảng chủ yếu để trưng cho đủ, nhưng phải bố trí gọn mắt, đúng phong cách dịch vụ công.
2. Màn chờ phải **xoay vòng nhiều slide**: bảng QR, video hướng dẫn, rồi các slide giới thiệu tính năng. Mỗi slide cần **đồng hồ nhỏ** cho biết còn bao lâu thì chuyển và slide tiếp theo là gì.

## Đọc trước

- Toàn bộ `kiosk-demo/`, gồm `QA.md` và `README.md`.
- Nhánh git `origin/claude/project-thread-niwgl3` là một demo React cũ làm cùng tính năng. **Chỉ đọc bằng `git show`**, không checkout hay merge. Lấy từ đó:
  - Nội dung slide tính năng: mảng `DEFAULT_CONFIG.slides` trong `frontend/src/pages/IdleDemo/idleConfig.ts`.
  - Cách tính thời gian cho slide video: `frameSeconds` và `VideoFrame` trong `frontend/src/pages/IdleDemo/IdleScreen.tsx`.
  - 4 tệp mẫu trong `frontend/src/pages/IdleDemo/shots/`:
    - `huong-dan-mau.webm`: video hướng dẫn mẫu, khoảng 0,5 MB.
    - `chat.jpg`, `portal.jpg`, `portal-full.jpg`: ảnh chụp giao diện. Claude đã xem, không có dữ liệu cá nhân.

  Lưu 4 tệp này vào `kiosk-demo/assets/demo/` bằng `git show <nhánh>:<đường dẫn> > <tệp>`, đọc ra dạng nhị phân, rồi so SHA-256 với blob trong git.

## Yêu cầu

### 1. Bảng QR

- Mặc định bố cục **"Một trang"** với **18 thủ tục đầu theo thứ tự `order`**. Hai thủ tục cuối, "Từ chối nhận di sản" và "Chuyển mục đích đất", mặc định bỏ tick. Admin tick lại được. Bố cục "Chia theo nhóm" vẫn giữ làm lựa chọn.
- Lưới đều, ít ô trống nhất: 18 mã thành 6×3 trên màn ngang, 3×6 trên màn dọc. Mọi thẻ cùng kích thước. Tên thủ tục tối đa 2 dòng, căn giữa, không bị cắt chữ.
- Phong cách dịch vụ công: nền sáng, header có logo và tên Trung tâm, màu đỏ `--brand` chỉ dùng làm điểm nhấn, phông Be Vietnam Pro. Tiêu đề trang là "Bảng niêm yết thủ tục hành chính", kèm một dòng hướng dẫn ngắn "Quét mã QR bằng điện thoại để xem hướng dẫn và nộp hồ sơ".
- Mã QR phải quét được: viền trắng 4 module, kích thước làm tròn theo số module như hiện tại.

### 2. Xoay vòng slide

Thứ tự mặc định, chạy vòng lặp:

| # | Slide | Thời gian mặc định |
|---|---|---|
| 1 | Bảng QR | 30 giây. Nếu chia theo nhóm thì mỗi trang 20 giây. |
| 2 | Video hướng dẫn | Chạy hết video |
| 3 | Chat AI pháp luật | 12 giây |
| 4 | Thủ tục thường gặp | 12 giây |
| 5 | Nộp hồ sơ trực tuyến | 12 giây |

- **Video:** phát không tiếng, tự chạy, hết video thì sang slide tiếp. Admin có thể đặt "giới hạn N giây" thay vì chạy hết. Video lỗi hoặc không phát được thì bỏ qua slide đó, không treo màn chờ.
- **Slide tính năng:** dùng tiêu đề, mô tả và 3 ý từ nhánh cũ. Hình minh họa bên phải dùng ảnh trong `assets/demo/`. Nền sáng, màu đỏ chỉ làm điểm nhấn. Mỗi slide một tính năng. Chỉ giới thiệu những gì kiosk đang có.
- Có hiệu ứng chuyển slide nhẹ, ví dụ mờ dần trong khoảng 300 ms.
- Người dân **không tự chuyển slide được**. Chạm bất kỳ đâu vẫn thoát màn chờ và vào thẳng app như hiện tại.

### 3. Đồng hồ chuyển slide

- Có ở **mọi slide**, đặt ở góc dưới. Gồm một vòng tròn hoặc thanh tiến trình nhỏ chạy mượt, kèm chữ kiểu **"Tiếp theo: Video hướng dẫn · 12 giây"**.
  - Slide video: đếm theo thời gian còn lại thật của video, hoặc theo giới hạn nếu admin đặt.
  - Bảng QR chia theo nhóm: đếm theo trang, chữ ghi "Trang tiếp theo" hoặc tên slide kế tiếp.
- Các chấm cho biết đang ở slide hay trang nào vẫn giữ.
- Chỉ còn đúng một slide và một trang thì không chuyển, nên ẩn đồng hồ.
- Dễ đọc từ khoảng 1 m nhưng không lấn bảng QR: chữ khoảng 16–20 px ở 1920×1080.

### 4. Admin "Màn chờ"

Giữ toàn bộ phần đang có, thêm:
- **Danh sách slide:** bật hoặc tắt từng slide, đổi thứ tự bằng nút mũi tên lên xuống, chỉnh thời gian của từng slide (QR, tính năng) hoặc chế độ "chạy hết video / giới hạn N giây" (video).
- **Kho video:**
  - Sẵn 1 video mẫu.
  - Tải lên MP4 hoặc WebM, tối đa 100 MB, lưu trong **IndexedDB** của trình duyệt. Ghi rõ "Video chỉ lưu trên trình duyệt này".
  - Xem tên, thời lượng, dung lượng. Đổi tên được.
  - Xóa được. Video đang được slide dùng thì phải gỡ khỏi slide trước khi xóa.
  - Slide video chọn video từ kho.
- "Xem trước màn chờ" chạy cả vòng slide với cấu hình đang sửa.
- "Khôi phục mặc định" đưa về cấu hình mặc định ở trên, gồm 18 thủ tục được chọn. Không xóa video đã tải lên.
- Cấu hình cũ trong `localStorage` từ vòng 1 không hợp lệ với cấu trúc mới thì dùng mặc định, không báo lỗi. Có thể đổi khóa lưu sang `-v2`.

## Không được đụng

- Chỉ sửa trong `kiosk-demo/`. Ngoài thư mục đó chỉ đọc, kể cả nhánh git cũ.
- Không tạo nhánh, không commit, không checkout, không deploy, không chạy `vercel`.
- Không xóa hay đổi `kiosk-demo/.vercel/` và `kiosk-demo/.env.local`. Hai thứ này do Vercel CLI tạo và đã được ignore.
- Không tải gì từ mạng. Mọi thứ cần dùng đều đã có trong repo.
- Không thêm dependency npm.

## Tiêu chí đạt

Kiểm tra bằng trình duyệt thật sau `npm run build` và `npm run preview`:

1. Màn chờ mặc định: slide QR có 18 mã, lưới 6×3 ở 1366×768 và 1920×1080, 3×6 ở 1080×1920. Không thẻ nào tràn khung, không tên nào bị cắt, kể cả ở 1024×768.
2. 18/18 QR giải mã đúng link, bằng ảnh chụp 1920×1080 và pyzbar như vòng trước.
3. Vòng slide chạy đúng thứ tự QR → video → 3 tính năng → QR, đúng thời gian mặc định. Đo bằng log thời điểm chuyển, sai số dưới 1 giây.
4. Đồng hồ hiện trên mọi slide. Chữ "Tiếp theo: …" đúng tên slide kế. Số giây giảm đều. Trên slide video, số giây khớp thời gian còn lại của video.
5. Video phát không tiếng, hết thì sang slide kế. Đặt giới hạn 5 giây thì chuyển sau 5 giây. Tắt slide video thì vòng bỏ qua nó. Video hỏng thì bị bỏ qua, màn chờ không treo.
6. Admin: tắt slide "Thủ tục thường gặp", đưa video lên đầu, đặt QR 10 giây, tải lên một video WebM hoặc MP4 nhỏ tự tạo (không dùng video có người thật) rồi gán cho slide video. Mở lại `/`: vòng chạy đúng cấu hình mới. Tải lại trang thì video vẫn còn trong kho. Xóa video đang dùng thì bị chặn kèm thông báo.
7. Chạm, bấm phím hoặc cuộn ở bất kỳ slide nào, kể cả slide video, đều thoát màn chờ vào tab 1 với phiên mới. Các tiêu chí vòng 1 về đếm ngược và xóa phiên vẫn đạt.
8. `npm run check` đạt, cập nhật số tệp trong `dist/` nếu thay đổi. `hcc-portal` vẫn `npm run check` đạt. `git diff -- hcc-portal frontend desktop-app` rỗng.
9. Không lỗi console.

## Báo cáo khi xong

- Cập nhật `kiosk-demo/QA.md` bằng mục "Vòng 2": kết quả từng tiêu chí (PASS, FAIL hoặc NOT RUN), bảng giải mã 18 QR, log thời điểm chuyển slide, SHA-256 của 4 tệp mẫu.
- Ảnh trong `kiosk-demo/.qa/`: slide QR 1920×1080, slide video, một slide tính năng có đồng hồ, trang admin phần danh sách slide và kho video.
- Danh sách tệp đã sửa hoặc thêm. Ghi rõ nếu `dist/` tăng dung lượng vì video mẫu.
