# App HCC bản nhẹ: cài đặt, kiểm tra, bàn giao

Cập nhật 25/12/2026. Cách tạo bộ cài: [DONG_GOI.md](DONG_GOI.md). Chi tiết kỹ thuật: [HANDOFF.md](HANDOFF.md).

## Đang có gì

- File cài: `CaiDat-HCC.exe`, 43,6 MB. Bản mới nhất: `2026.12.25.1022`.
  - Trên laptop: ngay thư mục gốc dự án, `CaiDat-HCC.exe` (không nằm trong git). Lần build sau, bộ cài mới vẫn ra trong `desktop-app/artifacts/lite-<ngày-giờ>/`.
  - Trên máy i3: `D:\AIPhapLuat\CaiDat-HCC.exe`, vẫn là bản cũ 1.0.0.
- Máy i3 đã cài bản 1.0.0 vào `D:\AIPhapLuat\HCC`, có hai biểu tượng trên màn hình chính.
- Mật khẩu gốc: `docs/operations.local/hcc-lite-mat-khau-goc.txt` trên laptop. Không ghi mật khẩu vào file này.

| Trong thư mục cài | Là gì |
|---|---|
| `HccLongPhu.exe` | App cho người dân |
| `HeThong\HccQuanTri.exe` | App quản trị, có mật khẩu |
| `DuLieu\` | Thủ tục, ảnh QR, video. Chỉ có trên máy đó |

## Cài lên máy mới

1. Chép `CaiDat-HCC.exe` sang máy và mở lên. Nếu Windows cảnh báo, chọn More info (Thông tin thêm), rồi Run anyway (Vẫn chạy). App chưa có chữ ký số nên có thể gặp cảnh báo này.
2. Chọn nơi cài. Mặc định `D:\HCC`, máy không có ổ D thì `C:\HCC`.
3. Đặt mật khẩu quản trị, từ 8 ký tự. Để trống thì dùng mật khẩu gốc.
4. Chọn biểu tượng cần tạo, bấm "Cài đặt".
5. Mở app quản trị, nhập mật khẩu. App tự tạo ảnh QR.
6. Mở app cho người dân, vào tab Chat AI, đăng nhập MISA một lần.

## Còn phải thử trên máy i3

- [ ] Mở app quản trị bằng mật khẩu gốc, thấy báo "Đã tạo sẵn thư mục dữ liệu và ảnh QR".
- [ ] Đổi mật khẩu quản trị.
- [ ] Bấm "Mở thư mục QR". Nếu Windows không cho mở, app phải ghi ra đường dẫn.
- [ ] Quét bằng điện thoại một mã trên màn hình và một ảnh trong thư mục QR.
- [ ] Tải một video lên, xem ở tab 6. Thử thêm một video gần 100 MB.
- [ ] Khi màn chờ hiện, chạm hoặc bấm chuột thì app quay lại.
- [ ] Bấm đúp `CaiDat-HCC.exe` và đi qua từng màn hình, xem Windows hoặc 360 có chặn không.
- [ ] Để app chạy nhiều giờ, xem máy có chậm dần không.

Đã thử được trên máy i3: file cài chạy xong và 360 không chặn, 6 tab mở được, màn chờ tự hiện khi không ai dùng, MISA còn đăng nhập sau màn chờ và sau khi cài lại.

## Cập nhật bản mới

Mở file cài mới và chọn đúng thư mục cũ. Lưu phần đang sửa trong app quản trị trước, vì bộ cài sẽ đóng cả hai app. `DuLieu`, mật khẩu và đăng nhập MISA được giữ.

## Khi có sự cố

| Tình huống | Cách làm |
|---|---|
| Quên mật khẩu quản trị | Bấm "Quên mật khẩu", dùng mật khẩu gốc để đặt lại |
| Báo "Không thấy thư mục dữ liệu" | `DuLieu` đã bị dời hoặc xóa. Tìm lại rồi bấm "Chọn thư mục có sẵn". Chỉ tạo mới khi đã mất hẳn |
| Đổi link hoặc tên thủ tục | In lại mã QR đã dán, app có nhắc |
| MISA bắt đăng nhập lại | Đăng nhập lại ngay trong tab Chat AI |

Nên chép `DuLieu` sang USB định kỳ.

## Khi bàn giao máy

- [ ] Quyết định giữ hay xóa biểu tượng "Quản trị HCC Long Phú" ngoài màn hình chính. Xóa biểu tượng không ảnh hưởng app.
- [ ] Gỡ quyền truy cập từ xa đã mở để hỗ trợ: khóa của laptop, OpenSSH Server, Tailscale. Cách gỡ nằm trong `docs/operations.local/server-tools/README.md`.
- [ ] Nếu máy chuyển cho người khác dùng: gỡ app, rồi xóa thư mục `%LOCALAPPDATA%\HccLongPhu`. Gỡ app không tự xóa đăng nhập MISA và mật khẩu quản trị nằm trong đó.

## Chưa chốt

- Có thêm dòng nhắc "Không nhập số căn cước hoặc thông tin riêng" phía trên tab Chat AI không.
