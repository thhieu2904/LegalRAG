# Đóng gói bản nhẹ

Một lệnh tạo ra một tệp `CaiDat-HCC.exe`. Chạy khoảng 4 phút trên laptop.

## Chạy

Mở PowerShell 7 ở thư mục gốc dự án:

```powershell
. .\desktop-app\artifacts\dotnet-sdk-10.0.302\env.ps1
```

```powershell
.\desktop-app\scripts\Package-Lite.ps1
```

Dòng đầu nạp .NET SDK đã giải nén, bỏ qua nếu máy đã cài SDK 10.0.302. Kết quả nằm ở `desktop-app/artifacts/lite-<ngày-giờ>/`:

| Tệp | Là gì |
|---|---|
| `CaiDat-HCC.exe` | Bộ cài, tệp duy nhất cần chép sang máy khác |
| `HCC\` | Các tệp sẽ được cài, để xem lại |
| `SHA256SUMS.txt` | Mã kiểm tra từng tệp trong `HCC\` |

Chỉ sửa code C# thì thêm `-SkipFrontend` để dùng lại giao diện đã build.

## Script làm gì

1. Đọc mật khẩu gốc và tạo bản băm. Mật khẩu không nằm trong gói.
2. Chạy test trong `desktop-app/Tests`. Có bài hỏng thì dừng, không tạo gói.
3. Build giao diện (`npm run build:lite`).
4. Build `HccLongPhu.exe` và `HccQuanTri.exe`, mỗi app một tệp, có sẵn .NET bên trong.
5. Gom giao diện, cấu hình và hướng dẫn vào `HeThong\`.
6. Dùng Inno Setup gói thành `CaiDat-HCC.exe` theo `desktop-app/Lite/CaiDat.iss`.

## Số phiên bản

Script tự đặt theo giờ build: `năm.tháng.ngày.giờphút`. Ví dụ build lúc 14:05 ngày 25/12/2026 thì ra `2026.12.25.1405`. Không cần sửa tay.

Xem máy đang dùng bản nào:

- Tiêu đề cửa sổ app quản trị.
- Cài đặt Windows, mục Ứng dụng đã cài.
- Chuột phải vào tệp exe, chọn Properties, thẻ Details.

Bản `1.0.0` là các bản làm trước 25/12/2026.

## Máy build cần có

| Thứ cần | Chỗ hiện tại | Trong git |
|---|---|---|
| Node và `frontend/node_modules` | Cài trên máy | Không |
| .NET SDK 10.0.302 | `desktop-app/artifacts/dotnet-sdk-10.0.302` | Không |
| Inno Setup 7.1.1 | `desktop-app/artifacts/inno-setup-7.1.1` | Không |
| Mật khẩu gốc | `docs/operations.local/hcc-lite-mat-khau-goc.txt`, lấy dòng cuối | Không |

Chuyển sang laptop khác phải mang theo hoặc tải lại bốn thứ này. Riêng tệp mật khẩu gốc không tải lại được: mất nó thì phải đặt mật khẩu gốc mới, và máy đã cài vẫn dùng mật khẩu gốc cũ cho đến khi được cài bản mới.

Inno Setup để chỗ khác thì truyền `-InnoSetup <đường dẫn ISCC.exe>`; tệp mật khẩu để chỗ khác thì truyền `-PasswordFile`.

## Kiểm tra trước khi giao

Test tự động không thay được bước cài thử. Với mỗi bản mới:

- [ ] Cài bản đang dùng, rồi cài đè bản mới vào cùng thư mục: `DuLieu` còn nguyên.
- [ ] Mở app quản trị, số phiên bản trên tiêu đề đúng với bản vừa build.
- [ ] Mở app người dân, xem tab 5, tab 6 và tab Chat AI.
- [ ] Gỡ app: `DuLieu` còn lại.

### Bản 2026.12.25.1022

Đã thử trên laptop ngày 25/12/2026, cài im lặng vào thư mục tạm:

- 370 bài test qua. Khi giả lập test hỏng, script dừng và không tạo gói.
- Cài bản 1.0.0 rồi cài đè: cả hai app lên đúng số phiên bản, tệp đặt sẵn trong `DuLieu` còn nguyên.
- Hai app mở và đóng bình thường, trang trên máy của tab 5, tab 6 và màn chờ đều trả lời.
- Bản băm khớp mật khẩu gốc, không có mật khẩu dạng chữ trong các tệp cấu hình và giao diện.
- Gỡ app xong, `DuLieu` còn lại và app không còn trong danh sách ứng dụng của Windows.

Chưa thử với bản này: bấm qua từng màn hình của bộ cài, đăng nhập MISA, cài lên máy i3.
