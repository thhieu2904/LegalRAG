# Báo cáo nghiệm thu demo màn chờ kiosk

Ngày kiểm thử 21/12/2026. Môi trường Edge Chromium headless trên Windows, sử dụng bản build tĩnh từ `kiosk-demo/` và server preview tại cổng 3020. Kiểm thử sử dụng CDP, hồ sơ trình duyệt riêng và dữ liệu giả. Kích thước viewport 1366×768 và 1920×1080, tỷ lệ điểm ảnh 1.

## Thư viện QR

- `qrcode-generator` phiên bản **1.4.4**, Kazuhiko Arase, giấy phép MIT. Tệp dùng nguyên bản `package/qrcode.js`, lưu tại `vendor/qrcode-generator.js`.
- Gói phát hành [npm](https://registry.npmjs.org/qrcode-generator/-/qrcode-generator-1.4.4.tgz), metadata phiên bản [dist.integrity](https://registry.npmjs.org/qrcode-generator/1.4.4).
- SHA-512 tính trực tiếp trên dữ liệu `.tgz` đã tải, so sánh phân biệt chữ hoa và chữ thường với `dist.integrity` từ metadata. **PASS** — hai giá trị giống hệt nhau.

  ```text
  sha512-HM7yY8O2ilqhmULxGMpcHSF1EhJJ9yBj8gvDEuZ6M+KGJ0YY2hKpnXvRD+hZPLrDVck3ExIGhmPtSdcjC+guuw==
  ```

- Gói npm thiếu LICENSE riêng. Sau khi được người dùng duyệt tải bổ sung, lấy [LICENSE từ kho chính thức của tác giả](https://raw.githubusercontent.com/kazuhikoarase/qrcode-generator/master/LICENSE) và lưu tại `assets/licenses/qrcode-generator.txt`. Nội dung ghi MIT, Copyright (c) 2009 Kazuhiko Arase, khớp thông báo trong JS phát hành.
- SHA-256 của tệp JS `18ae399f81182bc9de916e9c77b195df20cc58d6f2d55a62b085a299f1bf1780`.
- Mã QR hiển thị SVG, thư viện chạy tại chỗ, mức sửa lỗi M, vùng trắng bốn module mỗi cạnh. Không giữ `.tgz` và không cài gói vào `node_modules`.

## Kết quả tiêu chí chính

| Tiêu chí | Kết quả | Bằng chứng |
| --- | --- | --- |
| `npm run build` + `npm run preview` | PASS | 22 tệp public, server preview đã chạy, kiosk và admin được kiểm thử. |
| Mở `/` thấy hộp đếm ngược, hết 20 giây vào màn chờ | PASS | Đo được 20 giây; ảnh `countdown-1920.png`. |
| Bấm QR ở màn chờ để trở về tab 1, portal đúng 20 mục và `desktop=1` | PASS | DOM portal có 20 thẻ, tab Văn bản thường gặp được chọn, lần bấm được tiêu thụ trên màn chờ. |
| `?nhanh=1` có thời gian không chạm 15 giây và đếm ngược 5 giây | PASS | Đo được 15013 ms trước hộp đếm ngược, sau đó chờ hết 5 giây và vào màn chờ. |
| Gõ phím liên tục bên trong iframe lâu hơn thời gian không chạm | PASS | Gõ phím thật qua CDP liên tục hơn 20 giây, hộp đếm ngược không hiện. |
| Tiếp tục sử dụng giữ phiên | PASS | Câu hỏi chat đã gửi, bản nháp chat và nội dung tìm kiếm portal còn nguyên. |
| Hết đếm ngược xóa phiên và trở lại tab 1 khi đánh thức | PASS | Tìm kiếm trống, danh mục 20 thẻ, chat trở về ba tin nhắn mẫu và ô nhập trống. |
| Kết thúc và xóa thông tin, Xem màn chờ ngay | PASS | Hai thao tác đưa vào màn chờ ngay. |
| Chia theo nhóm 3 trang 9 / 5 / 6, xoay vòng | PASS | Hộ tịch → Chứng thực → Kinh doanh và Đất đai → Hộ tịch. |
| Không thanh cuộn 1366×768 và 1920×1080 | PASS | Kiểm tra viewport, kích thước scroll và vị trí của từng thẻ/QR/tên trong cả 3 trang. |
| Giải mã 20 QR từ ảnh 1920×1080 | PASS | 20/20 URL trùng nguyên văn catalog, xem bảng phía dưới. |
| Giải mã QR từ 3 ảnh 1366×768 | PASS | pyzbar nhận đủ 20 QR và cả 20 URL trùng catalog. |
| Admin bỏ chọn 2, đổi thời gian 5 giây, sửa link, thêm 1 | PASS | 19/21 thủ tục được chọn, URL HTTP bị chặn, URL HTTPS ngoài domain được cảnh báo và vẫn lưu. |
| Xem trước cấu hình chưa lưu | PASS | Admin xem trước 8 mã Hộ tịch khi localStorage vẫn trống. |
| Kiosk tải lại dùng cấu hình đã lưu | PASS | Hiển thị 8 + 4 + 7 = 19 mã; chuyển trang đo được 5071 ms. |
| QR đã sửa link | PASS | Giải mã ảnh `board-edited-1920.png` của `procedure-03` được `https://example.com/demo-hcc`, khớp giá trị sửa. |
| Một trang, xóa thủ tục tự thêm, khôi phục mặc định | PASS | Cấu hình đã sửa có 19 mã, vừa cả 2 viewport, chờ hơn 5 giây vẫn giữ trang; xóa thủ tục thêm và khôi phục đủ 20 thủ tục. |
| Chạm màn chờ, thao tác chuột/cuộn iframe, xóa bộ lọc | PASS | Chạm mô phỏng qua CDP thoát đúng một lần; di chuột và cuộn iframe kéo dài hơn 21 giây không hiện hộp; sau khi xóa phiên bộ lọc về Tất cả. |
| Cổng Dịch vụ công và Tra cứu hồ sơ mẫu | PASS | Liên kết thủ tục từ portal chọn tab Cổng Dịch vụ công; tra cứu hồ sơ giả và tab Chat AI hiển thị. |
| Một trang với 20 QR mặc định | PASS | 20 mã vừa cả 1920×1080 và 1366×768, không chuyển sau hơn 5 giây. |
| Bỏ qua nhóm rỗng, chỉnh thời gian không chạm/đếm ngược | PASS | Bỏ chọn Hộ tịch, hai trang còn lại quay vòng; 0,5 phút và đếm ngược 3 giây có hiệu lực thực tế. |
| Ba mục Admin mẫu | PASS | Tổng quan, Bộ thủ tục, Dọn dữ liệu đều có dòng ghi chú mẫu và hiển thị đúng. |
| Console | PASS | CDP ghi nhận 0 lỗi console và 0 ngoại lệ JavaScript trong cả bộ kiểm thử chính và bổ sung. |
| `npm run check` của kiosk-demo | PASS | 20 mục mặc định khớp danh mục nguồn; kiểm tra 22 tệp dist không có `localhost`, `127.0.0.1`, `/api/`. |
| `npm run check` của hcc-portal và `git diff -- hcc-portal` | PASS | Kiểm tra tên, URL và ID 20 mục đạt; diff rỗng. |
| Vercel, server, thiết bị kiosk cảm ứng vật lý | NOT RUN | Phạm vi demo local, thao tác cảm ứng được mô phỏng bằng Edge CDP. |

### Ghi chú triển khai

Admin mở mặc định mục Màn chờ để bên duyệt vào trực tiếp. Các đường dẫn thủ tục trong iframe portal chuyển sang tab Cổng Dịch vụ công mẫu. Khi bản build portal gốc chưa tồn tại hoặc đã cũ, script build chạy trên bản sao dưới `kiosk-demo/.build/`; mã và dữ liệu gốc trong `hcc-portal/` được đọc nguyên bản. Thử nghiệm Edge ngoài sandbox chỉ sử dụng loopback do hạn chế kết nối giữa các tiến trình trong sandbox ban đầu. Cấu hình browser chặn phân giải tên miền ngoài loopback trong phiên QA.

## Ảnh chụp và dữ liệu kiểm thử

Tất cả nằm trong `kiosk-demo/.qa/`, đã được khai báo bỏ qua trong `.gitignore` riêng.

| Màn hình | 1920×1080 | 1366×768 |
| --- | --- | --- |
| Hộp đếm ngược | [Ảnh](.qa/countdown-1920.png) | — |
| Hộ tịch | [Ảnh](.qa/board-civil-1920.png) | [Ảnh](.qa/board-civil-1366.png) |
| Chứng thực | [Ảnh](.qa/board-certification-1920.png) | [Ảnh](.qa/board-certification-1366.png) |
| Kinh doanh và Đất đai | [Ảnh](.qa/board-business-land-1920.png) | [Ảnh](.qa/board-business-land-1366.png) |
| Admin Màn chờ | [Ảnh](.qa/admin-man-cho-1920.png) | [Ảnh](.qa/admin-man-cho-1366.png) |
| Màn chờ cấu hình sửa | [Ảnh](.qa/board-edited-1920.png) | — |
| Một trang (19 mã) | [Ảnh](.qa/board-single-1920.png) | [Ảnh](.qa/board-single-1366.png) |
| Một trang (20 mã) | [Ảnh](.qa/board-single-default-1920.png) | [Ảnh](.qa/board-single-default-1366.png) |

- [Tổng quan](.qa/admin-overview.png), [Bộ thủ tục](.qa/admin-collections.png), [Dọn dữ liệu](.qa/admin-cleanup.png).
- [Cổng Dịch vụ công mẫu](.qa/kiosk-dvc-1920.png), [Tra cứu hồ sơ mẫu](.qa/kiosk-lookup-1920.png), [Chat AI mẫu](.qa/kiosk-chat-1920.png).
- [Kết quả CDP chính](.qa/browser-result.json), [kết quả CDP bổ sung](.qa/browser-extra-result.json), [URL giải mã và URL mong đợi dạng JSON](.qa/qr-decoded.json), [script trình duyệt](.qa/browser-qa.mjs), [script giải mã](.qa/decode.py).

## Danh sách tệp nguồn tạo mới

| Tệp | Mục đích |
| --- | --- |
| `.gitignore` | Bỏ qua kết quả build, QA và cấu hình deploy local. |
| `package.json`, `vercel.json` | Các script chạy, kiểm tra, build, preview và cấu hình xuất bản tĩnh. |
| `index.html`, `styles.css`, `kiosk.js` | Mô phỏng kiosk, giao diện, bộ đếm và quản lý phiên. |
| `config.js` | Cấu hình mặc định lấy từ danh mục portal và kiểm tra dữ liệu. |
| `board.js` | Tạo QR, bố cục theo số lượng thẻ, xoay trang, đánh thức kiosk. |
| `admin/index.html`, `admin/admin.css`, `admin/admin.js` | Admin mẫu và chức năng cấu hình màn chờ. |
| `scripts/build.mjs`, `scripts/check.mjs`, `scripts/serve.mjs` | Build tĩnh, xác minh, server preview. |
| `vendor/qrcode-generator.js`, `assets/licenses/qrcode-generator.txt` | JS phát hành đã kiểm tra và giấy phép MIT. |
| `README.md`, `QA.md` | Hướng dẫn chạy, lệnh deploy vào dự án riêng và báo cáo. |

Các tệp sinh tự động nằm trong `dist/`, `.build/` và `.qa/`. Không tạo branch, commit hay worktree. Lệnh triển khai sang dự án Vercel `hcc-long-phu-kiosk-demo` nằm trong [README.md](README.md) và chưa được chạy.

## Bảng giải mã 20 mã QR mặc định

Dùng pyzbar 0.1.9 và OpenCV 4.13.0 sẵn có tại `docs/operations.local/form-qa-20261005/runtime`. Cắt vùng SVG theo tọa độ DOM trên ảnh chụp thật (không giải mã dữ liệu SVG trực tiếp), đọc đúng một QR trên mỗi vùng rồi đối chiếu toàn bộ chuỗi URL, bao gồm hai ID và thứ tự query parameter. Bảng sắp xếp theo thứ tự catalog gốc. **20/20 PASS**.

| STT | Thủ tục | URL đọc từ QR | So sánh URL |
| --- | --- | --- | --- |
| 1 | Chứng thực bản sao | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e22-77ef-819f-e49460350904&formalityCaseId=019d2e45-9f74-7708-b183-4a33c75cddf8) | PASS (khớp) |
| 2 | Trích lục hộ tịch | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-867c-72db-b6a7-dcbd8c763807&formalityCaseId=019d62ec-f5f3-7429-afd0-1d8765b43722) | PASS (khớp) |
| 3 | Thủ tục ĐK kết hôn | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-a15eb239a6fe&formalityCaseId=019d4346-42c5-71a1-9328-f59faac00421) | PASS (khớp) |
| 4 | Xác nhận hôn nhân | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eb3-7019-bf3f-fc58c9ee44b9&formalityCaseId=019db0ca-2db5-749f-8967-9cd8d16b1b80) | PASS (khớp) |
| 5 | Đăng ký khai sinh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fe0-70ac-b9d6-5e9e20d6eef7&formalityCaseId=019dd20f-6f0d-72cd-9eca-fbc9d34053a6) | PASS (khớp) |
| 6 | Đăng ký khai tử | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-9c6c958f2da4&formalityCaseId=019d6642-b82d-75cb-b429-16055891d02c) | PASS (khớp) |
| 7 | Đăng ký kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d76d-737f-81b9-69258b07240b&formalityCaseId=019d2d41-c455-77e6-b794-851978dd6f26) | PASS (khớp) |
| 8 | Chứng thực chữ ký | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e2e-7359-b42f-d5dc8d74741b&formalityCaseId=019e765b-3568-746a-baed-ccf7b0ed2ceb) | PASS (khớp) |
| 9 | Cải chính thông tin | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-671e-714b-8fd6-8230c82f7867&formalityCaseId=019d46b2-6869-701e-bdec-de093fe3ed41) | PASS (khớp) |
| 10 | Làm lại khai sinh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eac-7598-b88b-15f8a61b366a&formalityCaseId=019db0c8-fec4-736c-bc7f-8c1c8200dd9b) | PASS (khớp) |
| 11 | Đính chính giấy đất | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-76cb-741b-996e-33d1ef50be50&formalityCaseId=019db442-12f1-725c-8fc2-925499bf4817) | PASS (khớp) |
| 12 | Đăng ký lại kết hôn | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6711-733d-b674-f82cb6606242&formalityCaseId=019db0b0-bfb7-708a-bb44-bba0f0ae7b4c) | PASS (khớp) |
| 13 | Kết hôn nước ngoài | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e13-728a-a0cd-635811d8432e&formalityCaseId=019db0ab-eb69-72ad-90e9-b06582975b20) | PASS (khớp) |
| 14 | Chấm dứt kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d748-72d1-848f-3607bc86e647&formalityCaseId=019d2d40-813b-75e0-b8e7-68c3707257c0) | PASS (khớp) |
| 15 | Thay đổi kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfc-d9ca-768c-a8f4-cc0dff5f41ed&formalityCaseId=019d2d41-218b-75ca-a39f-8948df4f68a0) | PASS (khớp) |
| 16 | Đăng ký đất đai | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-8678-770b-8917-1872078767cd&formalityCaseId=019db5d6-20e7-734e-931f-cef4ff956f81) | PASS (khớp) |
| 17 | Chứng thực hợp đồng | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e59-72ab-ae1a-a2985865d253&formalityCaseId=019db071-5310-75d8-a000-cb908a01be02) | PASS (khớp) |
| 18 | Chứng thực di sản | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-9daf-70da-8f48-223498332346&formalityCaseId=019e8cd2-ea69-723e-826c-ce7b795e5dda) | PASS (khớp) |
| 19 | Từ chối nhận di sản | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-95e6-7578-ba2d-d1b4373cd174&formalityCaseId=019db06d-9cb0-71c9-a933-c91345883110) | PASS (khớp) |
| 20 | chuyển mục đích đất | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-867b-703e-a311-18fc1df76fc8&formalityCaseId=019db5cc-268b-74fa-b56d-659369f3f901) | PASS (khớp) |

## Sửa sau review — 21/12/2026

- Ở khung 1024×768, trang Hộ tịch tính ra lưới 5 cột vừa khít từng pixel. Khi trình duyệt làm tròn kích thước, hàng bị xuống dòng thành 4 cột × 3 hàng nên tràn khung: hàng trên mất phần QR, thẻ cuối mất tên.
- Cách sửa: `board.js` chừa 2 px mỗi thẻ và 1 px cho cả hàng.
- Kiểm tra lại cả hai bố cục ở 1024×768, 1366×768, 1920×1080 và 1080×1920. Mọi trang đều có 0 thẻ tràn và 0 tên bị cắt. Riêng bố cục một trang ở 1024×768 chỉ còn mã QR 61 px, nên chỉ dùng khi màn hình lớn.
- Luồng `?nhanh=1` chạy lại đạt: gõ trong portal thì không hiện hộp đếm ngược; hết giờ thì xóa phiên và vào màn chờ.

## Vòng 2 — 21/12/2026

Kiểm thử trên bản tĩnh vòng 2 bằng Edge Chromium headless thật, điều khiển qua CDP trên Windows, server preview loopback. Viewport có tỷ lệ điểm ảnh 1. Giữ phần sửa chừa 2 px mỗi thẻ và 1 px mỗi hàng từ review vòng trước. Các ảnh, log và tệp kiểm thử vòng 2 dùng tiền tố `r2-` trong `.qa/`.

### Kết quả nghiệm thu

| Tiêu chí vòng 2 | Kết quả | Bằng chứng |
| --- | --- | --- |
| Mặc định một trang, 18 thủ tục đầu, hai thủ tục cuối bỏ tick | PASS | Admin hiện 18/20; tick lại 2 mục cuối cho đủ 20; mục đầu tiên đến thứ 18 đúng thứ tự catalog. |
| Lưới 6×3 ở 1366×768 và 1920×1080, 3×6 ở 1080×1920 | PASS | Đo tọa độ từng thẻ qua CDP, số thẻ mỗi hàng lần lượt 6/6/6 và 3/3/3/3/3/3. |
| Không tràn khung, không mất tên tại 1024×768 và ba kích thước trên | PASS | Đo toàn bộ thẻ, vùng QR, khung tên và chiều cao dòng; mọi thẻ cùng kích thước, tên đầy đủ tối đa 2 dòng; không phát sinh scrollbar. |
| QR có quiet zone 4 module, kích thước nguyên theo module | PASS | Dùng lại SVG mức M; cạnh QR nhỏ nhất lần lượt 183, 122, 183 và 122 px ở 1920×1080, 1366×768, 1080×1920 và 1024×768. |
| Giải mã 18/18 QR trên ảnh 1920×1080 | PASS | pyzbar đọc đúng cả 18 URL theo từng thẻ, so sánh nguyên văn với catalog. Bảng phía dưới. |
| Giải mã bổ sung tại 1366×768, 1080×1920 và 1024×768 | PASS | pyzbar đọc trực tiếp từng ảnh toàn màn hình: mỗi ảnh 18/18 URL khớp. |
| Vòng mặc định QR → video → Chat AI → Thủ tục thường gặp → Nộp hồ sơ trực tuyến → QR | PASS | Log `default` ghi đủ sáu lần xuất hiện, tổng 126,041 giây; sai số từng slide dưới 1 giây. |
| Đồng hồ mọi slide, đúng tên tiếp theo và giây giảm đều | PASS | QR và ba tính năng hiện đúng tên/giây; video hiển thị theo `currentTime` và thời lượng thực. Khi tải metadata, đồng hồ tạm hiện Đang tải. |
| Video chạy không tiếng, hết video tự chuyển | PASS | Video mẫu `duration=59,7`, muted/autoplay/không controls; chuyển tự nhiên sau 60,008 giây tính từ lúc vào slide (gồm tải và khởi động). |
| Giới hạn video 5 giây | PASS | Đếm theo thời gian phát, chuyển khi `currentTime` đủ 5 giây; đo từ lúc vào slide 5,447 giây (gồm tải/khởi động). Sai số 0,447 giây. |
| Tắt video hoặc video hỏng thì bỏ qua | PASS | Slide tắt không có trong vòng; một bản ghi WebM hỏng giả lập trong IndexedDB bị loại khỏi vòng, tự chuyển QR, không treo. |
| Tắt Thủ tục thường gặp, đưa video lên đầu, QR 10 giây | PASS | Lưu bằng Admin, mở lại kiosk, đo vòng Video → QR → Chat AI → Nộp hồ sơ → Video. QR đo 10,011 giây. |
| Tải video nhỏ tự tạo, xem tên/dung lượng/thời lượng và chọn cho slide | PASS | Tạo bằng canvas và MediaRecorder, nội dung đồ họa đơn giản, `r2-synthetic.webm` 8.336 byte (~8,1 KiB), hiển thị 0:02 trong kho và phát được. |
| Xem trước cả vòng dùng bản nháp chưa lưu | PASS | Preview mở video vừa chọn, tự chuyển slide QR; localStorage chưa nhận thay đổi cho đến khi lưu. |
| Tải lại còn video, đổi tên và bảo vệ video đang dùng | PASS | Reload Admin vẫn có video; tên đã đổi còn nguyên sau reload; nút Xóa video đang được tham chiếu hiện thông báo chặn. |
| Xóa video sau khi gỡ khỏi slide | PASS | Đổi nguồn video và lưu trước, xóa được bản ghi video hỏng dùng để kiểm thử. |
| Khôi phục mặc định không mất video tải lên | PASS | Khôi phục đủ 18 thủ tục, năm slide đúng thứ tự, sample được gán lại, video tải lên vẫn còn. |
| Chia theo nhóm, đồng hồ trang tiếp theo và một trang duy nhất | PASS | Mặc định nhóm 9/4/5 với 20 giây/trang (check); browser kiểm tra xoay 9 → 4 → 5 ở 2 giây/trang và chữ Trang tiếp theo. Khi chỉ còn QR một trang, đồng hồ ẩn và trang giữ nguyên. |
| Thoát màn chờ từ slide QR/video/tính năng | PASS | CDP phát touch trên QR và video, phím Escape trong video, cuộn trong tính năng; quay lại tab 1 với portal 20 mục. |
| Hồi quy đếm ngược, Tiếp tục, xóa phiên vòng 1 | PASS | Hộp mặc định 20 giây; `?nhanh=1` gõ iframe hơn 15 giây không hiện hộp; giữ nội dung chat/tìm kiếm khi tiếp tục; hết 15 + 5 giây xóa tìm kiếm, lọc và chat, đánh thức về tab 1. Nút kết thúc/mở màn chờ ngay hoạt động. |
| Cấu hình v1 không hợp lệ dùng mặc định | PASS | Browser thử khóa v1 và dữ liệu v2 không hợp lệ; màn chờ mở đúng 18 QR và thứ tự mặc định, không lỗi. |
| `npm run build`, `npm run preview`, `npm run check` | PASS | Build 27 tệp, preview local chạy được WebM, check đối chiếu danh mục/18 lựa chọn/5 slide/4 asset và quét nội dung dist. |
| `hcc-portal npm run check`, `git diff -- hcc-portal frontend desktop-app` | PASS | Check portal đạt, diff các thư mục trên rỗng. |
| Không lỗi console | PASS | Bộ QA chính và chụp lại tính năng đều ghi 0 lỗi console/ngoại lệ JavaScript. |
| Vercel và thiết bị cảm ứng vật lý | NOT RUN | Vòng 2 được nghiệm thu local theo phạm vi; thao tác cảm ứng phát từ CDP. |

Kiểm tra bố cục ban đầu phát hiện QR 1366×768 chỉ đạt 61 px do làm tròn xuống một module/pixel. Giảm phần padding và vùng chữ vừa đủ đã đưa cạnh QR lên 122 px (hai pixel mỗi module), giữ nguyên lưới 6×3 và tên đầy đủ. Ảnh/bằng chứng cuối dùng bản đã sửa.

### Log thời điểm chuyển slide

Timestamp là `performance.now()` tại lúc DOM chuyển `data-frame`, chuẩn hóa từ thời điểm slide đầu. Video lấy thời lượng phát thực từ phần tử HTML video; thời gian thực tế dưới đây bao gồm thời điểm nạp/khởi động. Sai số tính bằng giây từ lần chuyển sang slide sau.

**Cấu hình mặc định**

| Slide xuất hiện | Từ đầu (s) | Thời lượng kỳ vọng (s) | Đo (s) | Sai số (s) |
| --- | ---: | ---: | ---: | ---: |
| Bảng QR | 0,000 | 30,000 | 30,010 | 0,010 |
| Video hướng dẫn | 30,010 | 59,700 | 60,008 | 0,308 |
| Chat AI pháp luật | 90,017 | 12,000 | 12,007 | 0,007 |
| Thủ tục thường gặp | 102,024 | 12,000 | 12,006 | 0,006 |
| Nộp hồ sơ trực tuyến | 114,030 | 12,000 | 12,011 | 0,011 |
| Bảng QR, bắt đầu vòng mới | 126,041 | — | — | — |

**Cấu hình Admin đã chỉnh**

| Slide xuất hiện | Từ đầu (s) | Đo (s) |
| --- | ---: | ---: |
| Video tổng hợp QA | 0,000 | 2,482 |
| Bảng QR | 2,482 | 10,011 |
| Chat AI pháp luật | 12,493 | 12,010 |
| Nộp hồ sơ trực tuyến | 24,503 | 12,006 |
| Video, vòng mới | 36,508 | — |

**Giới hạn video 5 giây:** video mẫu xuất hiện ở 0,000 s, Bảng QR xuất hiện ở 5,447 s. Khi video mẫu đang phát, `duration=59,7`, `currentTime=0,6541` và đồng hồ `Tiếp theo: Chat AI pháp luật · 60 giây` (làm tròn lên).

Log gốc tại [.qa/r2-browser-result.json](.qa/r2-browser-result.json), trường `timings`. Cấu hình cũ được thử bằng hồ sơ trình duyệt QA riêng. Trình duyệt chặn phân giải tên miền ngoài loopback trong kỳ kiểm thử; phiên QA không tải tài nguyên mạng.

### SHA-256 của bốn tệp minh họa

Đọc blob bằng `git show` từ `origin/claude/project-thread-niwgl3:frontend/src/pages/IdleDemo/shots/<tên tệp>` dưới dạng buffer nhị phân. So SHA-256 của buffer blob với tệp đã ghi và xác nhận bốn giá trị trùng nhau. Dữ liệu gốc được lưu trong `assets/demo/`.

| Tệp | Số byte | SHA-256 | Kết quả |
| --- | ---: | --- | --- |
| `huong-dan-mau.webm` | 516.438 | `c133b88f87b1d6fee9422fc977fd078a790b28636a08cab07f164e6fcffe2fbc` | PASS |
| `chat.jpg` | 53.436 | `3ad7a0d91c6a14f2328830396532b18279ef8f3733c7e936ba6345c9ec95654a` | PASS |
| `portal.jpg` | 68.736 | `3acf396c30f1fec66331897bc66235b44e254cd821f7fa28e0f03bc7d892ff5a` | PASS |
| `portal-full.jpg` | 102.237 | `a4daa73bce5bec439f611b1e2612de2fb53e99fe6f9ce48a215a0e6d614d9265` | PASS |

### Ảnh chụp vòng 2

| Màn hình | Ảnh |
| --- | --- |
| QR mặc định, 1920×1080 | [.qa/r2-qr-1920x1080.png](.qa/r2-qr-1920x1080.png) |
| QR 1366×768, 1080×1920, 1024×768 | [1366×768](.qa/r2-qr-1366x768.png) · [1080×1920](.qa/r2-qr-1080x1920.png) · [1024×768](.qa/r2-qr-1024x768.png) |
| Video mẫu kèm đồng hồ | [.qa/r2-video-1920.png](.qa/r2-video-1920.png) |
| Chat AI pháp luật kèm đồng hồ | [.qa/r2-feature-chat-clock-1920.png](.qa/r2-feature-chat-clock-1920.png) |
| Admin danh sách slide | [.qa/r2-admin-slides-1920.png](.qa/r2-admin-slides-1920.png) |
| Admin kho video | [.qa/r2-admin-videos-1920.png](.qa/r2-admin-videos-1920.png) |
| Admin sau chỉnh slide, sau tải video | [Danh sách đã chỉnh](.qa/r2-admin-slides-edited.png) · [Kho đã tải](.qa/r2-admin-videos-uploaded.png) |

Dữ liệu kiểm thử gồm [.qa/r2-browser-result.json](.qa/r2-browser-result.json), [.qa/r2-qr-decoded.json](.qa/r2-qr-decoded.json), [.qa/browser-r2.mjs](.qa/browser-r2.mjs), [.qa/decode-r2.py](.qa/decode-r2.py) và tệp WebM tổng hợp QA. Ảnh Chat AI rõ nét được chụp bổ sung sau khi hiệu ứng 300 ms kết thúc, với ba slide tính năng được bật; xem [.qa/r2-presentation-result.json](.qa/r2-presentation-result.json).

### Tệp sửa và thêm

| Loại | Tệp |
| --- | --- |
| Sửa | `board.js`, `config.js`, `kiosk.js`, `styles.css` |
| Sửa | `admin/index.html`, `admin/admin.js`, `admin/admin.css` |
| Sửa | `scripts/build.mjs`, `scripts/check.mjs`, `scripts/serve.mjs` |
| Sửa | `README.md`, `QA.md` |
| Thêm | `videos.js` (kho video IndexedDB, đọc metadata, đổi tên/xóa/khôi phục video mẫu) |
| Thêm | `assets/demo/huong-dan-mau.webm`, `assets/demo/chat.jpg`, `assets/demo/portal.jpg`, `assets/demo/portal-full.jpg` |
| Bằng chứng bỏ qua Git | Các tệp `r2-*`, `browser-r2.mjs`, `decode-r2.py` trong `.qa/`; build 27 tệp trong `dist/`. |

`dist/` tăng từ 22 tệp (646.954 byte) lên 27 tệp (1.419.778 byte), tăng 772.824 byte. Video mẫu chiếm 516.438 byte và ba ảnh chiếm 224.409 byte; tổng bốn asset là 740.847 byte. Tệp `videos.js` và các thay đổi JS/CSS/HTML còn lại chiếm phần dung lượng tăng còn lại. Các video người dùng tải lên nằm trong IndexedDB, dung lượng không tính vào `dist/`.

Đã giữ nguyên cấu trúc triển khai và dữ liệu `.vercel/`, `.env.local` của dự án. Không tạo branch, checkout, commit, merge hay deploy trong vòng 2.

### Bảng giải mã 18 QR vòng 2

pyzbar 0.1.9/OpenCV 4.13.0 đọc vùng SVG cắt từ ảnh chụp 1920×1080 theo tọa độ CDP. Đối chiếu toàn bộ URL, gồm cả `formalityId` và `formalityCaseId`, với catalog theo thứ tự nguồn. **18/18 PASS**.

| STT | Thủ tục | URL thực tế đọc từ QR | Kết quả |
| --- | --- | --- | --- |
| 1 | Chứng thực bản sao | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e22-77ef-819f-e49460350904&formalityCaseId=019d2e45-9f74-7708-b183-4a33c75cddf8) | PASS (khớp) |
| 2 | Trích lục hộ tịch | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-867c-72db-b6a7-dcbd8c763807&formalityCaseId=019d62ec-f5f3-7429-afd0-1d8765b43722) | PASS (khớp) |
| 3 | Thủ tục ĐK kết hôn | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-a15eb239a6fe&formalityCaseId=019d4346-42c5-71a1-9328-f59faac00421) | PASS (khớp) |
| 4 | Xác nhận hôn nhân | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eb3-7019-bf3f-fc58c9ee44b9&formalityCaseId=019db0ca-2db5-749f-8967-9cd8d16b1b80) | PASS (khớp) |
| 5 | Đăng ký khai sinh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fe0-70ac-b9d6-5e9e20d6eef7&formalityCaseId=019dd20f-6f0d-72cd-9eca-fbc9d34053a6) | PASS (khớp) |
| 6 | Đăng ký khai tử | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-9c6c958f2da4&formalityCaseId=019d6642-b82d-75cb-b429-16055891d02c) | PASS (khớp) |
| 7 | Đăng ký kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d76d-737f-81b9-69258b07240b&formalityCaseId=019d2d41-c455-77e6-b794-851978dd6f26) | PASS (khớp) |
| 8 | Chứng thực chữ ký | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e2e-7359-b42f-d5dc8d74741b&formalityCaseId=019e765b-3568-746a-baed-ccf7b0ed2ceb) | PASS (khớp) |
| 9 | Cải chính thông tin | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-671e-714b-8fd6-8230c82f7867&formalityCaseId=019d46b2-6869-701e-bdec-de093fe3ed41) | PASS (khớp) |
| 10 | Làm lại khai sinh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eac-7598-b88b-15f8a61b366a&formalityCaseId=019db0c8-fec4-736c-bc7f-8c1c8200dd9b) | PASS (khớp) |
| 11 | Đính chính giấy đất | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-76cb-741b-996e-33d1ef50be50&formalityCaseId=019db442-12f1-725c-8fc2-925499bf4817) | PASS (khớp) |
| 12 | Đăng ký lại kết hôn | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6711-733d-b674-f82cb6606242&formalityCaseId=019db0b0-bfb7-708a-bb44-bba0f0ae7b4c) | PASS (khớp) |
| 13 | Kết hôn nước ngoài | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e13-728a-a0cd-635811d8432e&formalityCaseId=019db0ab-eb69-72ad-90e9-b06582975b20) | PASS (khớp) |
| 14 | Chấm dứt kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d748-72d1-848f-3607bc86e647&formalityCaseId=019d2d40-813b-75e0-b8e7-68c3707257c0) | PASS (khớp) |
| 15 | Thay đổi kinh doanh | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfc-d9ca-768c-a8f4-cc0dff5f41ed&formalityCaseId=019d2d41-218b-75ca-a39f-8948df4f68a0) | PASS (khớp) |
| 16 | Đăng ký đất đai | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-8678-770b-8917-1872078767cd&formalityCaseId=019db5d6-20e7-734e-931f-cef4ff956f81) | PASS (khớp) |
| 17 | Chứng thực hợp đồng | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e59-72ab-ae1a-a2985865d253&formalityCaseId=019db071-5310-75d8-a000-cb908a01be02) | PASS (khớp) |
| 18 | Chứng thực di sản | [URL giải mã](https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-9daf-70da-8f48-223498332346&formalityCaseId=019e8cd2-ea69-723e-826c-ce7b795e5dda) | PASS (khớp) |
