# Demo màn chờ kiosk HCC Long Phú

Web tĩnh mô phỏng app Windows của Trung tâm Phục vụ hành chính công xã Long Phú. Chỉ cần Node.js, không cài thư viện npm cho demo.

## Chạy local

Từ thư mục `kiosk-demo/`:

```powershell
npm run build
npm run check
npm run preview
```

- `http://127.0.0.1:3020/` mở kiosk với hộp đếm ngược khi khởi động.
- `http://127.0.0.1:3020/?nhanh=1` dùng 15 giây không chạm và 5 giây đếm ngược.
- `http://127.0.0.1:3020/admin/` mở cấu hình màn chờ trong Admin Panel demo.

`npm run dev` cũng build và phục vụ bản tĩnh. Thay đổi mã nguồn cần chạy lại lệnh để build. Cấu hình được lưu theo origin trong trình duyệt. Nút Xem trước màn chờ sử dụng các thay đổi đang chỉnh và có thể vào chế độ toàn màn hình nếu trình duyệt cho phép.

## Vòng slide mặc định

Màn chờ bắt đầu bằng bảng 18 QR trên một trang (30 giây), tiếp theo là video mẫu chạy hết và ba slide Chat AI pháp luật, Thủ tục thường gặp, Nộp hồ sơ trực tuyến (12 giây mỗi slide). Khi chọn bố cục Chia theo nhóm, mỗi trang QR dùng thời gian riêng mặc định 20 giây. Đồng hồ ở góc dưới hiển thị slide tiếp theo và thời gian còn lại; chạm hoặc thao tác bàn phím/chuột để quay lại kiosk.

Admin có thể bật/tắt, đổi thứ tự, sửa thời lượng và chọn video cho slide. Kho video nhận MP4/WebM tối đa 100 MB mỗi tệp, lưu video tải lên bằng IndexedDB trên origin của bản demo. Cấu hình vòng 2 dùng khóa `hcc-kiosk-settings-v2`; cấu hình vòng 1 sẽ dùng mặc định vòng 2. Khôi phục mặc định đặt lại danh sách slide và 18 QR, đồng thời giữ video đã tải lên.

Build sao chép 12 tệp public từ `../hcc-portal/dist/` sau khi đối chiếu byte với nguồn. Khi bản build chưa tồn tại hoặc cũ, nó chạy script build gốc của portal trên một bản sao trong `.build/` rồi sao chép kết quả. Kiosk lấy danh mục mặc định từ chính `dist/portal/data/catalog.json`. Logo, font Be Vietnam Pro, giấy phép font và icon đi cùng portal.

Bản build vòng 2 có 27 tệp public, bao gồm một video mẫu và ba ảnh giao diện lấy từ nhánh demo cũ bằng Git. SHA-256 và dung lượng chi tiết nằm trong báo cáo [QA.md](QA.md).

Chat AI, Cổng Dịch vụ công, Tra cứu hồ sơ và ba mục admin cũ dùng dữ liệu minh họa. Khi người dùng chọn một liên kết thủ tục trong portal, demo hiển thị tên thủ tục ở tab Cổng Dịch vụ công để mô phỏng điều hướng của app Windows.

## Xuất bản lên một dự án Vercel mới

Các lệnh dưới đây dành cho người triển khai, từ `kiosk-demo/` trong repo. Cần Vercel CLI đã có sẵn và tài khoản đã đăng nhập. Bản prebuilt chỉ tải nội dung `dist/` từ build local lên dự án mới. Kiểm tra tên dự án khi liên kết là `hcc-long-phu-kiosk-demo`.

```powershell
npm run build
npm run check
vercel link --yes --project hcc-long-phu-kiosk-demo

New-Item -ItemType Directory -Force -Path .vercel/output/static | Out-Null
Copy-Item -Path dist/* -Destination .vercel/output/static -Recurse -Force
$outputConfig = @{
    version = 3
    routes = @(
        @{ src = '/admin'; status = 308; headers = @{ Location = '/admin/' } }
        @{ src = '/portal'; status = 308; headers = @{ Location = '/portal/' } }
        @{ src = '/'; dest = '/index.html' }
        @{ src = '/admin/'; dest = '/admin/index.html' }
        @{ src = '/portal/'; dest = '/portal/index.html' }
        @{ handle = 'filesystem' }
    )
}
$outputConfig | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath .vercel/output/config.json -Encoding utf8
vercel deploy --prebuilt --prod
```

Nếu đã có thư mục `.vercel/output/static` từ lần triển khai trước, tạo thư mục đó mới trước khi copy `dist/*` để tránh tệp build cũ còn sót. Cấu hình admin sau khi deploy được lưu trong origin của bản deploy; mỗi trình duyệt cấu hình riêng.

## Giấy phép

QR Code Generator for JavaScript `qrcode-generator@1.4.4`, tác giả Kazuhiko Arase, MIT. Tệp JS từ gói phát hành npm, giấy phép từ repo chính thức của tác giả. Chi tiết SHA-512, nguồn, kiểm thử và bằng chứng có trong `QA.md`.
