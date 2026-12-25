# Trung tâm HCC Long Phú — Windows 1.0.0

App C# WinForms, .NET 10 (`net10.0-windows`), SDK **10.0.302**, NuGet **Microsoft.Web.WebView2 1.0.4258.31**. SDK chỉ được pin trong `desktop-app/global.json`. Chọn WinForms vì SDK/WindowsDesktop đang có và khung native nhẹ; giữ nguyên React/backend. Logo gốc được sao chép nguyên byte từ `frontend/public/LOGO_HCC.jpg` và chuyển định dạng ICO, không thiết kế lại. Sáu tab native có icon, bo góc, chữ thích ứng chiều rộng và màu chọn; WebView mặc định zoom 110% để dễ đọc. Chat có CSS gọn riêng cho desktop; giao diện web độc lập giữ nguyên.

## Chạy local

Windows x64, Windows 10/11 còn được .NET 10 và Evergreen Runtime hỗ trợ. Gói publish self-contained có .NET 10 bên trong, **vẫn cần Microsoft Edge WebView2 Evergreen Runtime riêng**. App báo thiếu runtime; không tự tải/cài. Không cần quyền Administrator. Không autostart; không tự khởi động Docker. Chạy `HccLongPhu.exe` trong thư mục gói. Cửa sổ mở phóng to, có thu nhỏ/khôi phục/co giãn/đóng.

`appsettings.json` là cấu hình đang dùng. Hai bản mẫu `appsettings.local.json` và `appsettings.server.json` dùng cùng binary, riêng ChatUrl/ChatHealthUrl. Local: frontend 3006; query health 18002 theo `scripts/dev/form-dev.ps1`. Server: frontend 3000; query health 8002 **cần xác minh trên server trước triển khai**. App thêm `?desktop=1` vào ChatUrl. Header/navigation/footer web chỉ ẩn khi chọn chế độ này; chế độ theo session của WebView tiếp tục khi chuyển chat → form hoặc reload form. Website độc lập giữ giao diện hiện có.

Nếu cần frontend QA local, chạy `scripts/dev/form-dev.ps1 -Action frontend` từ repo khi 3006 đang trống. Lệnh này chỉ mở Vite với API local đã cấu hình; không chạy Docker. App vẫn mở khi frontend/backend chưa sẵn sàng: thông báo chưa kết nối, nút Thử lại. Health HTTP 200 không chứng minh model RAG sẵn sàng; xem QA.md.

### Tab "Chat AI" mở trang ngoài

Thêm `AssistantUrl` vào `appsettings.json` thì tab 3 mở địa chỉ đó thay cho Chat AI local. Bỏ dòng này thì app chạy như cũ.

```json
"AssistantUrl": "https://luatvietnammisa.aicongvu.gov.vn/chat"
```

- Địa chỉ phải là `https`, không phải loopback và không kèm tài khoản. Sai thì app báo không đọc được cấu hình.
- Tab dùng hồ sơ WebView2 riêng tên `misa`: không kiểm tra `ChatHealthUrl`, không vào được loopback, không được cấp camera và micro.
- Khi hết lượt dùng, hồ sơ này giữ cookie và bộ nhớ của trang để không phải đăng nhập lại. Cookie của các trang khác mở từ tab 3, lịch sử duyệt, lịch sử tải và dữ liệu tự điền bị xóa. Các tab còn lại vẫn xóa toàn bộ.
- `ChatUrl` vẫn bắt buộc: tab 5, tab 6 và màn chờ lấy địa chỉ từ đó.

### Bản nhẹ: dữ liệu ngay trên máy

`"DataDirectory": "DuLieu"` trong `appsettings.json` bật máy chủ nhỏ trong app (chỉ nghe localhost). Tab 5, tab 6 và màn chờ lấy nội dung từ thư mục đó, không cần Docker; `ChatUrl` và `AdminApiUrl` trong tệp cấu hình không còn được dùng. Bỏ dòng này thì app chạy như cũ. Sửa nội dung bằng `HeThong\HccQuanTri.exe`.

Đóng gói thành một tệp `CaiDat-HCC.exe` (cần Node, .NET SDK trong `PATH`, và Inno Setup 7 tại `artifacts/inno-setup-7.1.1` hoặc truyền `-InnoSetup`):

```powershell
.\desktop-app\scripts\Package-Lite.ps1
```

Mật khẩu gốc đọc từ dòng cuối của `docs/operations.local/hcc-lite-mat-khau-goc.txt`; gói chỉ chứa bản băm. Kết quả ở `desktop-app/artifacts/lite-*/`. Hướng dẫn đầy đủ: [docs/hcc-lite/DONG_GOI.md](../docs/hcc-lite/DONG_GOI.md).

## Build / publish / đóng gói

Trong PowerShell ở repo:

```powershell
.\desktop-app\scripts\Build.ps1 -Publish
.\desktop-app\scripts\Package.ps1
```

Restore dùng `packages.lock.json` và chế độ locked sau lần đầu. `-UpdateLock` chỉ dùng khi chủ động nâng dependency. Cache NuGet/SDK và artifact nằm trong `desktop-app/`, không đổi SDK repo khác. Mỗi lần publish tạo thư mục mới `desktop-app/artifacts/publish-*/` (đường dẫn mới nhất trong `artifacts/latest-publish.txt`); gói sạch local/server ở `desktop-app/artifacts/release-*/`, SHA-256 từng tệp trong SHA256SUMS.txt. Mỗi gói gồm EXE chính, DLL cần thiết, config và hướng dẫn; không phải EXE đơn lẻ. Không đóng gói profile QA, dữ liệu thật, source backend, tài liệu kết nối, .env hoặc khóa.

## Shortcut và bước server

**Đã cài và kiểm thử trên server ngày 2026-10-08**, tại `D:\LegalRAG-Desktop`, Desktop của `ADMIN\Admin`. Đã mở bằng shortcut thật, tải portal 20 mục và Chat AI có câu trả lời thật qua frontend 3000/backend 8002. 11 container, Compose/env, BAT và 12 shortcut cũ giữ nguyên. Task QA tạm được người dùng duyệt riêng, không có trigger, chạy quyền thường và đã xóa; Arguments của shortcut trở về rỗng. App không autostart. Bộ QA server mở rộng đạt 15/15 mục: điều hướng/Back, nháp, Chat → form, QR ảnh giả, sửa 37 ô và hủy/lưu DOCX thật; mất kết nối/Thử lại được kiểm tra trong phiên riêng. Camera trực tiếp, mic tiếng Việt, đăng nhập SSO và in giấy vẫn NOT RUN. Bố cục mở bằng Word native chưa nghiệm thu vì công cụ xuất PDF bị treo; dữ liệu DOCX đã kiểm tra. Các lần triển khai/cập nhật tiếp theo phải kiểm tra đích và backup app trước khi copy; cài app không cần build Docker.

Sau khi đã copy gói vào đích được duyệt, chạy bằng tài khoản người sử dụng:

```powershell
.\New-Shortcut.ps1 -AppDirectory 'D:\LegalRAG-Desktop' -WhatIf
.\New-Shortcut.ps1 -AppDirectory 'D:\LegalRAG-Desktop'
```

Script lấy Desktop của người đang chạy (gồm Desktop chuyển vị trí/OneDrive), icon lấy từ EXE, không thay shortcut đã trỏ sang app khác. Có thể truyền `-DesktopDirectory` đã kiểm tra. Không ghi Desktop trong bước build. Local QA dùng thư mục Desktop giả riêng trong workspace để kiểm tra cấu trúc `.lnk`; không tương đương mở shortcut trên Desktop thật.

Khi nâng cấp, đóng app, backup thư mục app/config và shortcut hiện có; copy vào thư mục app đã xác định. Quay lại: đóng app mới, phục hồi thư mục/config/shortcut đã backup. Không sửa `D:\LegalRAG`, BAT/Docker launcher, Admin shortcut, Compose/env hoặc dữ liệu. Kiểm tra app trong phiên Windows tương tác; SSH thành công không chứng minh UI server.

## Dọn thư mục ngoài

Admin cấu hình đường dẫn và lịch trên web. App Windows đang mở nhận lượt qua địa chỉ loopback trong `AdminApiUrl`. Lượt chạy nền không thêm hộp thoại hay nút trên giao diện. Tệp đủ điều kiện được xóa qua Windows, không đưa vào Thùng rác. Khi app mở lại, server giao lượt gần nhất còn chờ theo lịch.

Người triển khai đặt `cleanup-agent.json` cạnh EXE với trường JSON `Key` khớp cấu hình admin-service. Tệp này được loại khỏi Git, gói và manifest SHA-256. Nếu thiếu cấu hình API hoặc mã hợp lệ thì chức năng tắt. Sổ tạm và dữ liệu đối chiếu nằm trong `%LOCALAPPDATA%\HccLongPhu\Cleanup`. Tệp `corrupt-*` và `rejected-*` được giữ tại đó để kiểm tra.

`--qa` mặc định tắt cleanup. Muốn thử thật, chạy thêm `--qa-cleanup <thư mục QA>` và trỏ `AdminApiUrl` tới cổng QA. Agent đọc mã từ thư mục QA, ghi vào thư mục con `state` và chỉ nhận việc trong thư mục con `files`. Giới hạn này được kiểm tra cả trước và sau khi lấy đường dẫn thật từ Windows.

## Thử màn chờ và hai tab mới trên máy phát triển

Từ repo, chạy API dev ở một terminal. Thêm `--sample-video` để nạp `kiosk-demo/assets/demo/huong-dan-mau.webm` vào kho ngay khi mở phiên.

```powershell
uv run --with-requirements admin-service/requirements.txt scripts/dev/idle-dev.py --sample-video
```

API dùng router thật, DB trong bộ nhớ và video trong thư mục tạm. Phiên chỉ nghe ở `127.0.0.1:18001` và nhận thao tác ghi từ frontend dev. Có thể đổi cổng bằng `--port` và origin tương ứng bằng `--origin`.

Ở terminal khác, chạy frontend:

```powershell
cd frontend
$env:VITE_ADMIN_SERVICE_URL = 'http://127.0.0.1:18001'
npm run dev -- --host localhost --port 3006 --strictPort
```

Mở `http://localhost:3006/admin/idle-screen`, đăng nhập bằng tài khoản `idle-dev` và mật khẩu tạm in ở terminal API. Video mẫu có ngay ở `/video-huong-dan`. Muốn phát video mẫu trên màn chờ, chọn nó trong slide Video hướng dẫn rồi lưu.

Build app theo mục trên. Tạo bản sao `appsettings.local.json` thành `appsettings.qa.json` cạnh EXE, đặt `ChatUrl` là `http://localhost:3006/chat` và `AdminApiUrl` là `http://127.0.0.1:18001`. Mở EXE với cấu hình và profile QA riêng:

```powershell
.\HccLongPhu.exe --config '.\appsettings.qa.json' --qa --qa-idle --data-dir '.\browser-qa'
```

## Màn chờ

Admin cấu hình ở trang **Màn chờ** (`/admin/idle-screen`): bật/tắt, số **phút** không ai dùng, số giây hỏi "Bạn còn đang sử dụng?", danh sách slide (bảng QR, video lưu MinIO, giới thiệu tính năng) và danh mục thủ tục. App đọc `GET {AdminApiUrl}/idle-screen/config` mỗi phút (không cần mã, chỉ loopback) và giữ bản cuối trong `BrowserData\idle-settings.json`. Màn chờ chỉ hoạt động sau khi có cấu hình hợp lệ từ API hoặc cache. Trong phiên `--qa`, dùng thêm `--qa-idle` để bật chức năng.

App đo thời gian không chạm/chuột/phím bằng `GetLastInputInfo` của Windows, nên thao tác trong cả sáu tab (kể cả Cổng DVC) đều tính. Hết giờ: hiện hộp "Bạn còn đang sử dụng?" đếm ngược; chạm bất kỳ đâu để ở lại. Hết đếm ngược: xóa dữ liệu trình duyệt (cookie, storage, cache) của mọi hồ sơ đang dùng, đóng popup, hủy cả sáu tab rồi phủ trang `/man-cho` của frontend (môi trường WebView riêng `BrowserData\idle`, cho phép tự phát video). Một chạm bất kỳ trở về tab đầu, đã tải sẵn phía sau. Khi mỗi hồ sơ được dùng lần đầu sau khi mở app, dữ liệu của lần chạy trước cũng bị xóa. Chỉ giữ lựa chọn giọng đọc (`voiceSettings`, lưu `BrowserData\voice-settings.json`). Lịch sử chat phía server vẫn do mục Dọn dữ liệu xử lý. Khi đang mở hộp Lưu tệp hoặc thông báo, app không bắt đầu hỏi. Nếu video hướng dẫn đang tiến thời gian phát thì app giữ phiên. Từ lúc video tạm dừng, kết thúc hoặc ngừng tiến, app chờ lại đủ số phút đã cấu hình.

## Điều hướng và quyền

Thủ tục niêm yết và Video hướng dẫn nằm sau bốn tab đầu. Có thể dùng Ctrl+1 đến Ctrl+6 để chuyển tab. Mỗi tab tạo WebView2 khi cần, giữ instance khi đổi tab. Portal, DVC (tab 2+4 dùng chung profile) và nội bộ (Chat và hai tab mới dùng chung profile) có các profile riêng dưới `%LOCALAPPDATA%\HccLongPhu\BrowserData`, không lấy Chrome profile. Không có native bridge/host objects/web messaging. Trang public bị chặn điều hướng tới file/native protocol/loopback/IP; nội dung HTTPS và cảnh báo TLS vẫn do runtime quản lý. Camera/mic chỉ xin quyền runtime ở origin Chat được cấu hình; không tự cấp quyền, không lưu quyết định vào profile. Download dùng hộp thoại Lưu tệp, chỉ ghi đích người dùng chọn.

Link thủ tục `tim-kiem-thu-tuc-hanh-chinh` từ đúng origin portal chuyển vào tab Cổng DVC. Thẻ ở `/niem-yet` trên origin Chat mở đích HTTPS được phép trong tab Cổng DVC. Những popup khác dùng WebView2 mới trong cùng environment của opener, giữ NewWindow/deferral để hỗ trợ SSO. Cửa sổ phụ hiện host nguồn trong tiêu đề để nhận diện. Login/SSO phải kiểm tra bằng người dùng; chưa cam kết cổng chấp nhận embedded browser. Không lưu lâu dài bản nháp qua đóng app/crash/reload.

Frontend cũ trên server được hỗ trợ bằng CSS desktop riêng của client, có kiểm tra chính xác origin loopback được cấu hình, query/session `desktop=1` và route chat/forms. Chỉ ẩn header/footer/layout của LegalRAG trong WebView nội bộ; website độc lập và các trang ngoài không nhận CSS này. Khi frontend đã có desktop mode thì client giữ chế độ của frontend. Cài app không cần thay image/container Docker.

Chat AI trong app tự đọc câu trả lời mới theo mặc định. App khởi tạo lựa chọn này trong hồ sơ WebView2 khi chưa có thiết lập bật hoặc tắt. Giọng, tốc độ và âm lượng đã chọn trong hồ sơ được giữ nguyên.

Trong Chat AI của app, mục **Văn bản tham khảo** hiển thị tên nguồn và độ tương đồng. Nút tải PDF nguồn được ẩn. Biểu mẫu đính kèm vẫn có **Điền form** và hỗ trợ **Tải Word** trên trang điền.

QA server một lần: `--interactive-shortcut-test <thư mục ảnh>` chạy coordinator trong phiên Windows người sử dụng, chụp Desktop và mở shortcut thật. Khi shortcut tạm có `--qa --data-dir <profile riêng> --qa-server-capture <thư mục ảnh>`, app chụp giao diện rồi gửi một câu hỏi QA qua frontend và chờ câu trả lời có nguồn. Sau QA, trả shortcut về Arguments rỗng. Chế độ này chỉ được gọi rõ ràng để nghiệm thu, không chạy thường/autostart; không điều khiển đăng nhập hoặc quyền mic/camera. Nếu chạy từ SSH, cần quyền QA tương tác được người dùng duyệt riêng; không tự tạo scheduled task.

Tài liệu đã đối chiếu: [Microsoft NewWindowRequested](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.newwindowrequested), [bảo mật WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security), [phân phối Runtime](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution).

## QA riêng

```powershell
.\HccLongPhu.exe --qa --data-dir 'D:\Personal\LegalRAG\desktop-app\artifacts\qa\profile'
```

QA ghi `qa-state.json` gồm trạng thái native, DPI, số tab đã khởi tạo và runtime; không ghi transcript, câu hỏi hay nội dung form. `--qa-debug-port <port>` chỉ bật khi có `--qa`, dùng kiểm tra DOM/runtime của profile riêng qua loopback (Chat: port, portal: port+1, DVC: port+2); không có trong shortcut/gói chạy thường. Không dùng QA debug khi nhập hồ sơ/credentials thật. `--qa-size 900 640` mở cửa sổ QA ở kích thước nhỏ để kiểm tra render native; chạy thường vẫn mở phóng to. Dữ liệu QA và gói sạch tách biệt. Kiểm tra policy bằng `dotnet run --project desktop-app/Tests/PolicyTests.csproj`; đây không phải bằng chứng SSO/thiết bị thật. Xem **QA.md** để biết PASS/FAIL/NOT RUN và giới hạn.

## QA toàn luồng server

Chạy rõ ràng `--qa --data-dir <profile QA riêng> --qa-suite <thư mục kết quả>` để thực hiện bộ kiểm thử với dữ liệu giả. Thư mục kết quả phải có `synthetic-qr.png`. Bài kiểm tra chỉ gửi câu hỏi công khai, không đăng nhập/nộp hồ sơ; giữ backend và Docker đang chạy. Các probe mất kết nối dùng endpoint loopback tạm/profile riêng, không tắt dịch vụ thật. Hộp lưu Word được điều khiển chỉ trong phiên QA, đúng origin nội bộ, title/ProcessId của app, ghi vào thư mục downloads riêng. Chạy thường luôn để người dùng chọn nơi lưu hoặc hủy.

`DownloadStarting` lấy deferral và mở hộp thoại sau khi callback WebView2 đã trả về, theo [mô hình luồng WebView2 của Microsoft](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/threading-model). QA dùng input chuột thật trong WebView cho nút tải; không tự cho phép quyền tải nhiều tệp, camera hoặc mic.
