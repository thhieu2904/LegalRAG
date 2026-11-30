# Tiện ích HCC — Xã Long Phú

Website tĩnh độc lập của **Trung tâm Phục vụ hành chính công xã Long Phú**. Phạm vi đã thu gọn theo tin nhắn ngày 07/10/2026: **20 thủ tục thường gặp**, header tên Trung tâm, logo và màu đỏ–vàng. Có tìm kiếm tiếng Việt có/không dấu, lọc theo nhóm và bố cục PC/mobile.

Production: [tien-ich-hcc-long-phu.vercel.app](https://tien-ich-hcc-long-phu.vercel.app/).

Link nhúng C#: [chế độ desktop](https://tien-ich-hcc-long-phu.vercel.app/?desktop=1).

## Chạy tại máy

Không cần cài thư viện; chỉ cần Node.js.

```powershell
cd D:\Personal\LegalRAG\hcc-portal
npm run dev
```

Mở `http://127.0.0.1:3010/`. Dùng `?desktop=1` để ẩn header và phần giới thiệu lớn, giữ nguyên tìm kiếm và 20 thủ tục khi nhúng trong app C#. Web không có bốn tab của app.

## Sửa nội dung và nhận diện

- `data/catalog.json`: tên, nhóm, biểu tượng, từ khóa bổ sung và URL. Giữ nguyên `formalityId`, `formalityCaseId` và query parameters từ nguồn.
- `assets/logo-hcc.jpg`: logo có sẵn trong dự án, sao chép nguyên bản.
- `styles.css`: màu nhận diện ở `--brand`, `--brand-dark`, `--accent`.
- `index.html`: tên Trung tâm và phần giới thiệu.

Toàn bộ thẻ thủ tục là liên kết trực tiếp, mở trong tab mới. App C# có thể xử lý sự kiện mở cửa sổ mới của WebView2 khi tích hợp sau.

## Kiểm tra và xuất bản tĩnh

```powershell
npm run check
npm run build
npm run preview
```

`dist/` chứa đúng 12 tệp tĩnh cần đưa lên hosting, gồm mã trang, danh mục, logo, font và giấy phép sử dụng; không chứa mã server xem trước, tài liệu nội bộ hay dữ liệu khác trong LegalRAG. Có thể dùng Vercel hoặc hosting tĩnh khác, với build command `npm run build` và output directory `dist`.

Check đối chiếu từng tên/URL và thứ tự với `../docs/planning/HCC_PORTAL_DESKTOP_BRIEF.md` khi chạy trong workspace gốc; nếu tách thư mục này ra, bước đối chiếu nguồn sẽ báo `NOT RUN`.

Không có backend, database, Chatbot, API local, quét căn cước hoặc Chat AI. Danh mục đầy đủ ban đầu vẫn nằm trong tài liệu nguồn; trang này chỉ hiển thị 20 thủ tục đã chốt.

## Thiết kế mới — 07/10/2026

Header trắng, logo gốc và tên Trung tâm rõ ràng; màu đỏ nhận diện dùng cho nút và trạng thái được chọn. Font **Be Vietnam Pro** được lưu trong thư mục trang, không tải font từ bên ngoài khi sử dụng. Icon Lucide dùng thống nhất, kèm giấy phép.

PC dùng bộ lọc ở bên trái và danh mục hai cột. Điện thoại đưa tìm kiếm lên trước bộ lọc, danh mục một cột; tên thủ tục 16 px, mỗi thẻ là một vùng bấm lớn. Trang không dùng chiều cao cố định.

- Font: nguồn [Google Fonts](https://github.com/google/fonts/tree/main/ofl/bevietnampro), giấy phép tại `assets/fonts/OFL.txt`.
- Icon: SVG từ Lucide trong workspace, giấy phép tại `assets/licenses/lucide.txt`; dữ liệu SVG được lưu độc lập trong `icons.js`.

## Kết quả kiểm tra bản thiết kế mới — 07/10/2026

- `npm run check`, `npm run build`, `git diff --check`: PASS.
- 20 tên, URL đầy đủ, `formalityId`, `formalityCaseId` và thứ tự: khớp tài liệu nguồn.
- Logo: SHA-256 khớp ảnh gốc trong frontend.
- Trình duyệt: tìm kiếm có/không dấu, chữ hoa, nhiều khoảng trắng, kết quả rỗng và đặt lại bộ lọc hoạt động; không ghi nhận lỗi console.
- Responsive: 320/390 px một cột; 768/1024/1440 px hai cột; không tràn ngang.
- `?desktop=1`: ẩn header/giới thiệu lớn; giữ tìm kiếm và 20 thủ tục.
- Vercel production: **PASS** — đã xuất bản và kiểm tra URL công khai; 12 tệp public khớp bản build theo từng byte.
- Trên production: đủ 20 mục, tìm `chung thuc` trả về 5 mục, lọc Đất đai trả về 3 mục; `?desktop=1` ẩn header/intro và giữ 20 mục. Logo tải được, không ghi nhận lỗi console.
- Chạy trong app C# thật, điện thoại thật/Zalo/Safari và luồng bên trong từng website đích: **NOT RUN**.

Ảnh và chi tiết kiểm tra bản mới lưu tại `../artifacts/hcc-portal-redesign-20261007/` trong workspace gốc. Thư mục `hcc-portal-20261007/` lưu bằng chứng của giao diện trước.

## Vercel production — 07/10/2026

- Project: `thhieus-projects/tien-ich-hcc-long-phu`.
- Deployment: `dpl_BTK8mnbmUYjUY8fnSs62mEw8GvkQ`, trạng thái **READY**, target **production**.
- `vercel.json`: framework Other, bỏ bước cài thư viện, build `npm run build`, output `dist`.
- `.vercelignore`: whitelist đúng 15 tệp nguồn cần build. `.vercel/` và `.env*` nằm trong ignore; không đưa lên deployment.
- Bằng chứng production: `../artifacts/hcc-portal-production-20261007/`.

Deploy lần sau từ thư mục này:

```powershell
npm run check
npm run build
vercel deploy --prod --yes --scope thhieus-projects
```

Nếu chuyển sang máy/thư mục khác, đăng nhập Vercel rồi liên kết lại project bằng `vercel link --yes --project tien-ich-hcc-long-phu --scope thhieus-projects`. Chưa cấu hình tự động deploy qua Git; lần xuất bản này dùng CLI, chưa commit/push.
