# App HCC bản nhẹ: bàn giao cho phiên mới

Cập nhật 25/12/2026. **Phần 1 và 2 đã có code, test và chạy trên laptop. Đã cài lên máy i3 ngày 23/12/2026. Phần 3 (file cài) đã cài lên máy i3 cùng ngày.** Tài liệu này thay cho mọi kế hoạch và prompt trước đó về MISA.

Cách cài, danh sách còn phải thử và việc khi bàn giao: [CAI_DAT.md](CAI_DAT.md). Cách tạo bộ cài: [DONG_GOI.md](DONG_GOI.md).

## Làm gì

Thêm một bản cài của app Windows (`desktop-app/`) cho máy không có card NVIDIA. Máy đầu tiên: i3-14100, RAM 16 GB, Intel UHD 730, Windows 11, có ổ D. Người dùng là người dân, nhiều cô chú lớn tuổi.

Khác bản hiện tại ở hai điểm:

1. Tab 3 "Chat AI" mở trang MISA thay cho AI local.
2. Nội dung tab 5, tab 6 và màn chờ lưu ngay trên máy, có app quản trị riêng để sửa.

Mọi thứ chạy trong phạm vi **một máy**. Không có máy chủ riêng, không cần máy khác. Chỉ tab 1 đến 4 cần mạng vì là trang web; tab 5, tab 6 và màn chờ phải chạy được khi mất mạng.

## Đã chốt

| Mục | Quyết định |
|---|---|
| Bản hiện tại | Giữ nguyên. Chung bộ code, bản nhẹ bật bằng cấu hình |
| 6 tab | Giữ đủ, đúng tên và thứ tự |
| Trang MISA | **Để nguyên**. Không ẩn nút, không chặn trang, không hộp hỏi. Phía sử dụng yêu cầu ngày 23/12/2026 |
| Tài khoản MISA | Của chủ máy, mỗi ấp một tài khoản. Đăng nhập ngay trong tab 3 |
| Hết lượt dùng | Xóa dữ liệu các tab khác như cũ, giữ đăng nhập MISA, mở lại trang hỏi mới |
| Docker | Không dùng cho bản này. Không phải lệnh cấm, chỉ là không cần |
| Quản trị | App riêng, không mở Chrome/Edge, có mật khẩu. Tạo QR, tải video, chỉnh slide và thời gian chờ |
| Mật khẩu khôi phục | Chính là mật khẩu gốc, gói cài chứa bản băm. Mục đích là tránh táy máy, không chống hacker |
| QR | Lưu cả link lẫn ảnh PNG để tái sử dụng |
| Video | Lưu tệp trên ổ cứng, đọc tới đâu phát tới đó |
| Cài đặt | Một file cài tự tạo app, thư mục, đường dẫn và hỏi mật khẩu quản trị |
| Thứ tự | Tab MISA trước, rồi quản trị, rồi bộ cài |

Đã bàn rồi **bỏ**, đừng làm lại: ẩn lịch sử và mục tài khoản MISA, chặn đổi mật khẩu, hộp hỏi khi rời trang chat, đăng nhập MISA qua app quản trị, màn hình "Chat AI tạm nghỉ", máy chủ chung cho nhiều máy, đổi tên và logo cho xã khác.

## Thư mục

```
D:\HCC\                       (không có ổ D thì C:\HCC; đổi được khi cài)
├── HccLongPhu.exe            người dân
├── HeThong\
│   └── HccQuanTri.exe        quản trị; cùng chỗ có Web, cấu hình, bộ gỡ
└── DuLieu\
    ├── cau-hinh.json
    ├── QR\*.png
    └── Video\
```

Đăng nhập MISA và bản băm mật khẩu quản trị nằm trong `%LOCALAPPDATA%\HccLongPhu`, không nằm trong `DuLieu`.

## Phần 1: tab 3 mở MISA

Đã làm ngày 23/12/2026, đúng các ý dưới đây. Cách bật ghi trong `desktop-app/README.md`.

- Quy tắc dọn nằm ở `ProfileWipe` trong `IdlePolicy.cs`; test ở `Tests/AssistantTests.cs`.
- Đã thử bằng cookie mẫu, không Docker: sau khi dọn và sau khi tắt mở app, cookie và bộ nhớ của MISA còn; cookie của `luatvietnam.vn`, Google và Cổng DVC bị xóa.
- Đã thử trên máy i3 thật ngày 23/12/2026: tab 1 đến 4 chạy, mở đủ 6 tab tốn khoảng 830 MB RAM, đăng nhập MISA thật còn sau khi tắt mở app. App ở `D:\AIPhapLuat\HCC`. Windows không báo có màn hình cảm ứng; máy có 360 Total Security.
- Đã build bằng .NET SDK 10.0.302 giải nén tại `desktop-app/artifacts/dotnet-sdk-10.0.302` (nạp bằng `env.ps1`, không cài vào Windows). Gói thử cho máy i3: `desktop-app/artifacts/ban-thu-i3-20261223`; gói này chưa có tab 5, tab 6, màn chờ và chưa tự xóa phiên.
- Bộ nhớ trang (localStorage) của các trang ngoài mở từ tab 3 chưa bị xóa, mới xóa cookie.

- `AppConfig.cs`: thêm `AssistantUrl` tùy chọn, kiểm tra như `PortalUrl`. Thiếu thì app chạy như cũ. Giá trị: `https://luatvietnammisa.aicongvu.gov.vn/chat`.
- `MainForm.cs`: có `AssistantUrl` thì tab 3 mở địa chỉ đó bằng hồ sơ WebView2 riêng tên `misa`. Không gọi `ChatHealthUrl`, không hiện "Chat AI chưa kết nối" (các chỗ kiểm tra `selected == 2` và `index == 2`).
- Hồ sơ `misa` không phải `internal`, nên không chạy `DesktopModeScript`, không vào được loopback, không được cấp camera và micro.
- Tab 5, tab 6 và màn chờ vẫn lấy địa chỉ từ `ChatUrl`.
- `MainForm.Idle.cs`: `WipeSessionAsync` và `WipeOnFirstUseAsync` không được xóa cookie và bộ nhớ trang của MISA. Vẫn hủy tab như các tab khác để nút "Quay lại" không mở lại câu của người trước.
- Cửa sổ phụ mở từ tab 3 (văn bản gốc ở `luatvietnam.vn`, đăng nhập Google) dùng chung hồ sơ `misa`. Khi dọn nên xóa cookie của các tên miền khác MISA, để đăng nhập trang ngoài không còn lại cho người sau. Đây là đề xuất, chưa thử.
- Test trong `desktop-app/Tests`: cấu hình cũ không đổi, `AssistantUrl` sai bị từ chối, quy tắc dọn dữ liệu theo từng hồ sơ.

## Phần 2: dữ liệu và app quản trị

Claude làm ngày 23/12/2026 theo mô tả màn hình người dùng đã đồng ý.

### Code ở đâu

- `desktop-app/LocalData/`: dữ liệu, máy chủ nhỏ, mật khẩu. Dùng chung cho hai app. Test ở `Tests/LocalDataTests.cs`.
- `desktop-app/QuanTri/`: app quản trị `HccQuanTri`.
- `desktop-app/Lite/`: `appsettings.json` và hướng dẫn đi kèm gói. `DataDirectory` là dòng bật dữ liệu trên máy; thiếu dòng này thì app chạy như cũ.
- `frontend/src/lite/`, `lite.html`, `vite.lite.config.ts`: giao diện bản nhẹ, build bằng `npm run build:lite`. Trang quản trị trên server và bản nhẹ dùng chung `IdleSettingsPage/sections.tsx`; bản nhẹ bỏ cột "Nhóm" vì không hiện ở đâu.
- `desktop-app/scripts/Package-Lite.ps1`: đóng gói, xem Phần 3.

### Đã thử trên laptop, không Docker

- Mật khẩu sai bị chặn; đổi mật khẩu; đặt lại bằng mật khẩu gốc; tự khóa và giữ phần đang sửa; hỏi khi đóng mà chưa lưu.
- Thêm thủ tục, đổi link (có nhắc in lại), tải ảnh, mở thư mục QR. Ảnh PNG khớp từng ô với mã tạo từ link.
- Tải video, đặt vào slide, không cho xóa video đang dùng, tua video.
- App người dân tự cập nhật sau khi Lưu, video đang phát không bị ngắt.
- Màn chờ hiện từ dữ liệu trên máy. Sau lượt dọn: cookie và bộ nhớ trang mẫu của MISA còn, của Cổng DVC đã xóa.
- Mất thư mục, tệp cấu hình hỏng, thiếu ảnh QR: xử lý đúng bảng bên dưới.

### Đã thử trên máy i3

- Gói `lite-20261223-143544`, 847 tệp khớp. 6 tab mở được. Màn chờ tự hiện theo đồng hồ; sau đó mở lại app, MISA thật vẫn còn đăng nhập.
- App quản trị mới mở tới màn hình mật khẩu, chưa ai lưu gì.

### Chưa thử

- App quản trị trên máy i3 (tạo `DuLieu`, lưu, "Mở thư mục QR"); quét ảnh QR bằng điện thoại; chạm để thoát màn chờ; video gần 100 MB trên app thật; chạy nhiều giờ.

### Màn hình đã chốt

- **Vào app:** nhập mật khẩu; "Quên mật khẩu" dùng mật khẩu gốc để đặt lại. Tự khóa sau 10 phút không dùng, không mất phần đang sửa.
- **Mật khẩu gốc** nằm ở `docs/operations.local/hcc-lite-mat-khau-goc.txt` (gitignore). Gói cài chỉ chứa bản băm. Chưa đổi mật khẩu thì dùng mật khẩu gốc để vào.
- **3 mục:** "Thủ tục và mã QR", "Video hướng dẫn", "Màn chờ". Nội dung lấy từ trang Màn chờ hiện có.
- **Ảnh QR** có tên thủ tục in dưới mã. Thủ tục có sẵn chỉ sửa hoặc ẩn, thủ tục tự thêm mới xóa được.

Lưu ý khi làm:

- Bộ nhớ trang của hồ sơ `internal` bị xóa ở mỗi lượt dọn, nên "danh sách đã nhớ" của tab 5 phải do máy chủ trong app giữ trong `%LOCALAPPDATA%\HccLongPhu`, không dựa vào `localStorage`.
- API ghi chỉ có trong app quản trị, chỉ chạy khi đã mở khóa và cần mã ngẫu nhiên theo phiên. App người dân không có đường ghi.
- `apiClient` chuyển về `/admin/login` khi gặp lỗi 401; bản nhẹ không được làm vậy.
- Đã thử Kestrel (`FrameworkReference Microsoft.AspNetCore.App`): build không cần tải thêm gói, chỉ nghe localhost, trả video theo đoạn (206).
- Trên máy i3, mở `explorer.exe` từ tác vụ tạm bị từ chối. Nút "Mở thư mục QR" phải thử trên máy đó và báo đường dẫn nếu không mở được.

### Ràng buộc kỹ thuật

- Mỗi app có máy chủ nhỏ trong tiến trình, chỉ nghe `localhost`: app người dân chỉ đọc, app quản trị đọc và ghi. Cổng bắt đầu từ 38080 (người dân) và 38180 (quản trị), bận thì thử cổng kế tiếp. `AppConfig` hiện bắt `ChatUrl` phải là loopback nên cách này dùng lại được `NavigationPolicy`, `IdleSettingsSource` và phần video.
- API theo `admin-service/src/idle/router.py`; quy tắc theo `idle/models.py` và `idle/database.py` (MP4/WebM tối đa 100 MB, link HTTPS, chống ghi đè theo phiên bản, không xóa video đang dùng).
- Giao diện quản trị dùng lại trang "Màn chờ" của `frontend/` (`src/pages/IdleSettingsPage`), menu chỉ còn mục đó. Màn hình mật khẩu là của app, không dùng đăng nhập LegalRAG cũ.
- `ADMIN_SERVICE_URL` trong `frontend/src/services/api/client.ts` cố định lúc build. Bản nhẹ cần gọi theo `location.origin`, bật bằng cờ build, không đổi bản hiện tại.
- App người dân theo dõi `DuLieu` và tự nạp lại, không ngắt video đang phát.
- Bấm Lưu thì tạo PNG. Sửa link thì tạo lại và nhắc in lại; xóa thủ tục thì xóa ảnh; thiếu ảnh thì tạo lại; trùng tên thì thêm số. Có nút "Tải ảnh" và "Mở thư mục QR". Trên màn hình vẫn vẽ mã từ link như `QrCode.tsx`.
- Tải và phát video theo từng đoạn, không nạp cả tệp vào RAM. Mỗi lúc chỉ phát một video.
- Slide mặc định về Chat AI phải bỏ ý "điền sẵn từ CCCD" và "tự đọc câu trả lời", vì bản nhẹ không có.

| Lỗi dữ liệu | Xử lý |
|---|---|
| Máy mới, chưa từng có dữ liệu | App quản trị tự tạo `DuLieu` và ảnh QR, không hỏi (người dùng góp ý 23/12/2026; bản trên máy i3 chưa có phần này) |
| Thư mục bị dời | Tìm cạnh app. Không thấy thì app quản trị cho chọn lại; không tự tạo thư mục trống |
| Tệp cấu hình hỏng | Dùng bản lưu gần nhất |
| Thiếu một video | Bỏ qua slide đó |
| Mất cả thư mục | Tab 1 đến 4 vẫn chạy; tab 5 dùng danh sách đã nhớ; tab 6 báo chưa có video |

## Phần 3: file cài

Làm ngày 23/12/2026. `scripts/Package-Lite.ps1` tạo một tệp `CaiDat-HCC.exe` (43,6 MB), kịch bản ở `Lite/CaiDat.iss`, câu chữ ở `Lite/TiengViet.isl`. Từ 25/12/2026 script tự chạy test trước và tự đặt số phiên bản theo giờ build.

- Mỗi app gom thành một tệp exe. Phần phụ, `Web`, cấu hình và bộ gỡ cài đặt nằm trong `HeThong`.
- Mặc định `D:\HCC`, không có ổ D thì `C:\HCC`. Cài theo tài khoản Windows đang dùng, không cần quyền quản trị.
- Hỏi mật khẩu quản trị ở lần đầu; để trống thì dùng mật khẩu gốc. Đã có mật khẩu thì không hỏi, và lệnh đặt mật khẩu của bộ cài không ghi đè được mật khẩu đang có.
- Hai biểu tượng Desktop, bỏ dấu được từng cái. Người dùng yêu cầu cả hai ngày 23/12/2026.
- Tạo `DuLieu` ở lần đầu. Máy từng có dữ liệu mà mất thư mục thì không tạo thư mục trống, để app quản trị còn cảnh báo.
- Cài đè: tự đóng app, giữ `DuLieu`, mật khẩu và đăng nhập MISA; dọn được bản chép tay nhiều tệp của ngày 23/12. Từ chối thư mục đang chứa bản hiện tại.
- Gỡ: giữ `DuLieu` và `%LOCALAPPDATA%\HccLongPhu` (gồm đăng nhập MISA). Khi giao máy cho người khác phải xóa tay thư mục thứ hai.
- Công cụ: Inno Setup 7.1.1 bung tại `desktop-app/artifacts/inno-setup-7.1.1`, người dùng đã đồng ý tải.
- Đã thử trên laptop: cài mới, mật khẩu sai, cài đè khi app đang mở, cài đè lên bản chép tay, chặn cài nhầm, mất dữ liệu, gỡ. Đã cài lên máy i3 chiều 23/12 bằng chế độ im lặng vào `D:\AIPhapLuat\HCC` (các thư mục cũ đã bị xóa vào Thùng rác lúc 15:39, chưa có dữ liệu nào được lưu); 360 không chặn. **Chưa thử:** bấm đúp file cài và đi qua từng màn hình trên máy đó. App chưa có chữ ký số nên Windows có thể cảnh báo.

## Đã thử thật ngày 23/12/2026

Dùng bản build 07/12/2026 với cấu hình tạm, trên máy dev.

- Trang MISA chạy trong app. Tắt mở app vẫn còn đăng nhập. Cookie `AILuatVietNam` có hạn một năm; MISA có thể cho hết phiên sớm hơn.
- Mở `/chat` luôn ra trang hỏi mới. Hội thoại đang mở vẫn ở `/chat`.
- Chưa đăng nhập thì `/chat` chuyển sang `/login`.
- Bấm điều luật: nội dung hiện ngay trong trang. Biểu tượng văn bản gốc mở `luatvietnam.vn` ở cửa sổ mới.
- Đăng xuất trong app không làm trình duyệt khác cùng tài khoản bị thoát.
- Trang MISA không cho nhúng iframe (`X-Frame-Options: SAMEORIGIN`), nên phải mở trực tiếp trong WebView2.
- RAM riêng của app: tab MISA 194 MB; thêm Cổng DVC 367 MB; thêm Tra cứu hồ sơ 432 MB.
- RAM đo bằng Edge, so với trang trống: 20 mã QR thêm khoảng 30 MB, 200 mã khoảng 40 MB, một video Full HD 37 MB thêm khoảng 160 đến 190 MB.

**Chưa thử:** RAM khi màn chờ chạy nhiều giờ.

## Rủi ro đã báo người dùng

- Người dân có thể bấm đăng xuất, xem câu hỏi cũ hoặc vào mục đổi mật khẩu MISA. Phía sử dụng chọn để nguyên.
- Câu hỏi được gửi lên MISA và lưu trong tài khoản. Quy ước của họ nói nhân viên đánh giá có thể đọc hội thoại.
- `DuLieu` chỉ có trên máy đó, cần chép dự phòng.

## Chưa chốt

- Dòng nhắc "Không nhập số căn cước hoặc thông tin riêng" phía trên tab 3. Nằm ở khung app, không sửa trang MISA. Hỏi lại người dùng.

## Trạng thái repo

- Nhánh `feat/desktop-misa-edition`, tạo từ `c99f57e`, chưa push.
- `docker-compose.yml` và `prod/old-config/docker-compose.base.yml` có thay đổi từ trước, `CLAUDE.md` chưa được commit. Đều không thuộc việc này, đừng add.
- Thư mục `ai-misa/` do người dùng thêm: hai bản hướng dẫn sử dụng AI Công vụ, một PDF danh sách tài khoản và ba ảnh. Phiên trước chưa mở các tệp này. **Không commit**, không chép tài khoản vào tài liệu hay code. Lúc ghi, thư mục chưa có trong `.gitignore`.

## Tiêu chí đạt

1. Mở app với cấu hình cũ: không khác trước.
2. Tắt Docker, bản nhẹ mở đủ 6 tab.
3. Đăng nhập MISA, hỏi một câu, để màn chờ hiện rồi chạm quay lại: vẫn đăng nhập, tab 3 là trang hỏi mới. Đăng nhập ở tab 2 thì đã bị xóa.
4. Thêm QR rồi quét được bằng điện thoại, cả trên màn hình lẫn ảnh PNG. Tải video, đổi slide, app người dân tự cập nhật.
5. Thử từng lỗi trong bảng dữ liệu. Cài đè không mất dữ liệu.
6. Màn chờ chạy nhiều giờ, RAM không tăng đều.
