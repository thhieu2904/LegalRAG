# Bàn giao triển khai app Windows HCC Long Phú

Chốt yêu cầu: 2026-10-08, Asia/Saigon. Đây là đặc tả và prompt cho phiên triển khai mới; không phải bằng chứng app đã được tạo, build hoặc cài lên server.

## 1. Nhiệm vụ

Hãy dựng ứng dụng Windows C# thật cho Trung tâm HCC Long Phú, build và chạy EXE để kiểm tra tại máy phát triển. Không dừng ở kế hoạch hoặc giao diện mô phỏng. Dùng WebView2 để mở các trang thật bên trong khung app do C# quản lý; giữ nguyên backend, Docker và luồng QR/giọng nói/Word hiện có.

Workspace: `D:\Personal\LegalRAG`. Ưu tiên đặt project mới trong thư mục riêng `desktop-app/`; kiểm tra mã nguồn thực tế và hướng dẫn AGENTS.md trước khi tạo project. Chọn WinForms hoặc WPF phù hợp sau khi kiểm tra SDK hiện có; ghi quyết định và phiên bản dependency, không yêu cầu người dùng chọn framework để tiếp tục.

Thực hiện giai đoạn local trước. Mục tiêu tiếp theo là một gói app dùng được trên máy server Windows, không phải viết một ứng dụng khác cho server. Không tạo chat/sub-agent mới, commit, push hoặc thay đổi production chỉ dựa vào tài liệu này.

## 2. Lựa chọn người dùng đã xác nhận

- Tên cửa sổ và shortcut: **Trung tâm HCC Long Phú**.
- Dùng logo HCC hiện có làm icon cửa sổ/EXE/shortcut. Nguồn: `frontend/public/LOGO_HCC.jpg`. Không thiết kế lại logo hoặc dùng icon của dự án khác.
- App có một EXE chính đặt trong thư mục riêng cùng cấu hình và dependency cần thiết. Trên server đặt ở ổ D; đường dẫn cụ thể phải kiểm tra trước khi ghi. Không bắt buộc toàn bộ gói chỉ có một tệp duy nhất.
- Người dùng bấm shortcut có icon trên Desktop để mở EXE. **Không tự mở khi đăng nhập Windows**, không tạo task scheduler/startup/service/tray hoặc cơ chế tự khởi động Docker.
- Mở cửa sổ ở trạng thái phóng to, vẫn có thu nhỏ, phóng to/khôi phục, đóng và co giãn. Không fullscreen/kiosk hoặc khóa người dùng vào app.
- Shortcut app khác với BAT khởi động Docker. Giữ nguyên các launcher và shortcut hiện có; không tự ghi đè để thay chúng bằng app mới.

## 3. Trải nghiệm app Windows

- Khung native C# với sáu tab ở đầu app. Không vẽ giao diện giả Chrome, thanh địa chỉ, tab trình duyệt giả hoặc khung website mô phỏng.
- Không hiển thị URL/domain thường trực, localhost, port, nhãn WebView2 hoặc thông số kỹ thuật trên UI sử dụng thông thường. URL nằm trong cấu hình điều hướng; người dùng chỉ cần chọn chức năng.
- Không có header website lớn và một hàng tab web lặp lại dưới hàng tab C#. Có thể giữ nhận diện gọn của app; nội dung và nhận diện của cổng nguồn thật không được giả mạo.
- Giữ đúng tên, dấu tiếng Việt và thứ tự bốn tab đầu. **Không đổi tab đầu thành Tiện ích HCC**, không đổi Chat AI thành tên khác:
  1. **Văn bản thường gặp**
  2. **Cổng Dịch vụ công**
  3. **Chat AI**
  4. **Tra cứu hồ sơ**
  5. **Thủ tục niêm yết**
  6. **Video hướng dẫn**
- Tải/lỗi/thử lại hiển thị bằng tên chức năng và ngôn ngữ dễ hiểu. Khi backend chưa chạy, app vẫn mở được; tab Chat AI báo chưa kết nối và cho thử lại, không giả vờ chat hoạt động.
- Bấm một thủ tục thông thường trong tab đầu thì mở trang nguồn trong tab Cổng Dịch vụ công, giữ nguyên khung app. Không mặc định bật một cửa sổ Chrome bên ngoài cho thao tác này.
- Màn chờ hiện sau hộp hỏi đếm ngược. App xóa phiên trước khi phủ trang màn chờ. Một chạm trở về Văn bản thường gặp. Video hướng dẫn đang phát và có tiến thời gian sẽ giữ phiên mở.
- Không thêm UI nhãn demo/bản tạm. Tuy nhiên, tài liệu nghiệm thu phải ghi đúng chức năng chưa được kiểm tra.

## 4. Đích của sáu tab và cấu hình hai máy

| Tab | Đích |
| --- | --- |
| Văn bản thường gặp | `https://tien-ich-hcc-long-phu.vercel.app/?desktop=1` |
| Cổng Dịch vụ công | `https://dichvucong.gov.vn/` |
| Chat AI, cấu hình local | `http://localhost:3006/chat` |
| Chat AI, cấu hình server | `http://localhost:3000/chat` |
| Tra cứu hồ sơ | `https://dichvucong.gov.vn/tra-cuu-ho-so` |
| Thủ tục niêm yết | Origin của ChatUrl + `/niem-yet` |
| Video hướng dẫn | Origin của ChatUrl + `/video-huong-dan` |

App đọc thời gian chờ qua `AdminApiUrl` và mở `/man-cho` trên origin ChatUrl. Hai tab cuối dùng profile nội bộ cùng Chat. Thẻ niêm yết mở liên kết hợp lệ trong tab Cổng Dịch vụ công.

- Hai đích Chat AI là cấu hình dự kiến theo repo/triển khai trước đó; kiểm tra lại trước khi chạy hoặc đưa lên server. Không trỏ máy người dùng công khai đến localhost của máy phát triển.
- Một codebase, cùng gói binary nếu tương thích; khác file cấu hình local/server. Không hardcode cổng dev vào bản đưa lên server hoặc bắt người dùng nhập URL vào thanh địa chỉ.
- Website Vercel hiện tại chỉ có **20 thủ tục thường gặp**, đã được làm riêng ở `hcc-portal/`. Không dựng lại danh mục trong C#, không thêm 9 thủ tục để đủ 29 và không tự publish lại website.
- Chế độ `?desktop=1` của website Vercel đã có. Chế độ desktop của frontend LegalRAG local là việc riêng, **chưa được xác nhận có sẵn**; phải kiểm tra và chỉ sửa đúng phần cần thiết.
- Dùng query/config chế độ desktop có chủ đích để ẩn header/navigation trùng của LegalRAG khi nằm trong app, giữ hoạt động khi đi từ chat sang form. Trang web dùng độc lập vẫn giữ giao diện bình thường và routes hiện có. Không sửa tên tab trong `frontend/src/constants/routes.constants.ts`.

## 5. WebView2, điều hướng và trạng thái

- Mỗi tab có WebView2 riêng, tạo lười khi cần và giữ instance khi đổi tab; không dùng một control Navigate lại cho cả bốn tab. Chuyển tab không làm mất bản nháp chat/form đang nhập. Không hứa lưu nháp qua đóng app/crash/reload khi chưa triển khai lưu dài hạn.
- Tải cổng DVC/tra cứu làm trang chính của WebView2, không nhúng iframe vào website trung gian để né chặn iframe.
- Xử lý `NewWindowRequested`: phân biệt link thủ tục thông thường với popup đăng nhập/SSO. Không ép mọi popup vào tab Cổng DVC làm mất opener hoặc hỏng đăng nhập. Dùng tài liệu Microsoft hiện hành để triển khai đúng.
- Popup/nguồn ngoài cần chính sách điều hướng rõ; không để URL bất kỳ gọi command, file hoặc native bridge. Không vô hiệu hóa TLS, cảnh báo bảo mật, xác thực hoặc quyền truy cập để giữ mọi thứ trong app.
- WebView2 dùng Edge/Chromium; **không coi Chrome chạy được mic là WebView2 chạy được mic**. Kiểm tra trên runtime thực sự được app dùng.
- Chạy app bằng quyền người dùng thường. Không cho trang Vercel/DVC hoặc trang ngoài đọc tệp, QR, cấu hình nhạy cảm hay gọi chức năng native của tab nội bộ.
- Dữ liệu trình duyệt/cache/log app có thư mục riêng và quyền ghi phù hợp, không lấy profile Google Chrome hiện có. Không log CCCD, transcript, câu hỏi hoặc nội dung form vào báo cáo nếu không cần thiết.
- Có xử lý thiếu runtime, mất mạng và backend chưa sẵn sàng; tránh crash toàn app và tránh tự cài phần mềm hoặc tự khởi động dịch vụ khi người dùng chưa yêu cầu.

## 6. Kiểm tra repo trước khi sửa

Đọc lần lượt:

1. `docs/planning/HCC_DESKTOP_APP_HANDOFF.md` — yêu cầu mới nhất, là tài liệu này.
2. `docs/planning/HCC_PORTAL_DESKTOP_BRIEF.md`, đặc biệt phần app C# và mục 10 — bản web thực tế chỉ có 20 thủ tục.
3. `docs/operations.local/desktop-shell-20261007/PLAN.md` — thiết kế P0, giới hạn kiểm thử và lịch sử launcher. Đây là thiết kế, không phải app C# hoàn thành.
4. `frontend/src/constants/routes.constants.ts`, `frontend/src/app/router.tsx`, `frontend/src/pages/ChatPage/index.tsx`, layout Header/PublicNavigation và luồng form — trước khi thêm chế độ desktop.
5. `frontend/src/pages/PublicPortal/data.ts` — nguồn cổng chính thức; không lấy UI mô phỏng làm đích thật.

Đối chiếu `git status`, project/SDK/package thực tế và các hướng dẫn repo. Tại lượt bàn giao chưa tìm thấy project C#; phải kiểm tra lại vì một phiên khác có thể đã bổ sung.

Repo đang có thay đổi frontend chưa commit, website `hcc-portal/` và nhiều tệp/thư mục không liên quan. Bảo toàn mọi thay đổi đó; không reset/checkout/prune, không `git add .`, không gộp tài liệu luận văn hoặc tệp nhạy cảm vào gói phát hành. Nếu sửa đụng phần người dùng đã thay đổi, đối chiếu diff và chỉ sửa trong phạm vi app/desktop mode.

Trang localhost:3006 hiện đang được người dùng mở tại mẫu khai sinh. Dùng cửa sổ/app/profile QA riêng; không reload, điều hướng hoặc làm mất bản nháp của tab đang mở đó. Không tắt dịch vụ dev đang chạy chỉ để thử một lệnh start khác.

## 7. Kết quả cần bàn giao ở local

- Source project C# trong thư mục riêng, cấu hình và icon gốc.
- Lệnh/script build và publish lặp lại được; chọn target Windows phù hợp, ghi rõ SDK/NuGet đã pin và yêu cầu WebView2 Runtime. Không đổi SDK một repo khác để né lỗi build.
- Gói có EXE chính, các dependency cần thiết, cấu hình local/server, hướng dẫn ngắn mở app và tạo shortcut có icon. Nếu publish self-contained .NET thì vẫn phải ghi rõ dependency WebView2 riêng; không hứa copy EXE là đủ trước khi kiểm tra gói.
- Script tạo shortcut theo đường dẫn EXE thực tế và Desktop của đúng người dùng; có kiểm tra tồn tại và tránh ghi đè shortcut khác. Không tự thay BAT/Docker launcher/Admin shortcut.
- Không tự ghi vào ổ D hoặc Desktop bên ngoài workspace trong bước build. Nếu cần cài/thử ở vị trí đó, giải thích đích và xin xác nhận phù hợp trước; luôn giữ artifact chạy thử riêng với gói sạch dùng để bàn giao.
- README và biên bản QA: cách chạy dev/server, dependency, phiên bản, kiểm tra PASS/FAIL/NOT RUN, các hạn chế và cách quay lại bản trước.

## 8. Checklist nghiệm thu thực tế

1. Build/publish app C#: kiểm tra EXE và gói, không chỉ compile một harness hoặc chụp mockup.
2. Chạy EXE và chụp UI thật: tên cửa sổ/icon, bốn tên tab, không address bar/header web lặp, mở phóng to và thu/phóng được. Kiểm tra tab không bị tràn/cắt khi co cửa sổ; ghi mức DPI thực sự đã thử.
3. Tab đầu tải production Vercel, có 20 mục, tìm kiếm/bộ lọc hoạt động trong WebView2. Bấm thủ tục mẫu mở đúng nguồn trong tab 2 và giữ khung app.
4. Tab 2/4 mở trang thật; kiểm tra Back/đổi tab/trạng thái tải khi cần. Không nộp hồ sơ, bấm số, thanh toán hoặc gửi dữ liệu thật chỉ để test. Đăng nhập/SSO do người dùng thao tác khi cần, không tự thu thập credentials.
5. Tab Chat AI dùng frontend đúng cấu hình; kiểm tra trạng thái backend không chạy. Nếu backend đã sẵn sàng, kiểm tra hành vi thật trong phạm vi được phép, không tự sửa/start/rebuild Docker.
6. Nhập một bản nháp thử trong app, đổi tab rồi quay lại để kiểm tra giữ trạng thái. Xóa dữ liệu thử thuộc phiên QA riêng, không đụng nháp người dùng.
7. QR: ảnh upload và camera capture/decoder là hai đường kiểm tra riêng. Dùng dữ liệu QR giả để QA, không đưa ảnh căn cước thật ra dịch vụ bên ngoài. Nếu không có camera sống thì ghi camera **NOT RUN**, không coi upload thành công là camera đã đạt.
8. Mic: feature detection, xin quyền đúng origin bằng thao tác người dùng, nhận tiếng Việt và điền ô trong app thật. Nếu chưa có người nói/mic hoặc WebView2 báo network thì ghi đúng; không giả event để gọi mic đã hoạt động. Giữ hướng dẫn gọn của UI hiện tại, không thêm banner kỹ thuật dài.
9. Word: tải file thật, hộp thoại/lưu file và mẫu xuất đúng; giữ template/marker hiện có. Không sửa mẫu Word trong MinIO/DB hoặc sao chép hồ sơ thật sang hệ thống khác để QA.
10. Báo cáo tách rõ source/build, UI native, web navigation, API, thiết bị thật và server. Không gọi production-ready nếu một chức năng bắt buộc đang FAIL; nếu chưa test thì ghi NOT RUN và nêu bước còn lại.

## 9. Bước server sau khi duyệt local

Mục tiêu đã thống nhất: một thư mục app riêng trên ổ D của server, EXE/config/dependency bên trong, shortcut **Trung tâm HCC Long Phú** có icon trên Desktop của người sử dụng. Không autostart. Đề xuất vị trí `D:\LegalRAG-Desktop`; chưa được xác nhận vị trí này tồn tại hoặc đang trống, phải kiểm tra trước khi copy.

- Đóng gói và chuẩn bị hướng dẫn trước; chỉ ghi/cài/cập nhật server sau khi người dùng duyệt bản local và xác nhận bước triển khai. Không kết nối server trong bước dựng local chỉ vì đã có tài liệu SSH.
- Khi được yêu cầu triển khai, đọc `docs/operations.local/SERVER_CONNECTION.md` và biên bản triển khai hiện hành. Tài liệu kết nối là nội bộ; không copy nó, khóa, `.env`, credentials hoặc log nhạy cảm vào artifact/public Git.
- Kiểm tra lại Tailscale/SSH, host key ghim, thư mục đích, đúng Desktop user, kiến trúc Windows, WebView2 Runtime và backend cổng 3000. Không tự mở rộng firewall/tailnet hoặc bỏ host-key checking khi kết nối lỗi; nếu không kết nối thì bàn giao gói để người dùng copy thủ công.
- Không đụng `D:\LegalRAG` Compose/env/launcher, `D:\LegalRAG-source`, dữ liệu MinIO/Postgres/model, shortcut Admin và các container ngoài phạm vi. Backup app/config/shortcut bị thay thế nếu có; không ghi đè thư mục chưa được xác định là của app này.
- Cài app C# không đòi hỏi build lại Docker. Nếu cần đưa chế độ desktop mới của React lên server, đó là bước release frontend riêng: kiểm tra contract source-runtime/Compose đang dùng, nêu chính xác image/container bị thay và xin xác nhận trước. Không suy đoán rằng đổi một tag frontend đơn lẻ chắc chắn tương thích launcher hiện tại.
- Đối chiếu EXE/config/artifact, chạy app tại phiên Windows tương tác của người dùng để kiểm tra shortcut/icon/nội dung; SSH chạy lệnh thành công không chứng minh app hiển thị đúng trên Desktop server.
- Camera/mic của server cần kiểm tra tại server. Nếu người dùng chưa tiện thử thì ghi **NOT RUN**, không suy từ kết quả máy phát triển.

## 10. Cách bắt đầu phiên mới

Không hỏi lại tên bốn tab, URL Vercel, logo, cách mở app hoặc lựa chọn cửa sổ đã chốt. Bắt đầu bằng kiểm tra repo/SDK và một kế hoạch thực thi ngắn, sau đó viết code, build và kiểm thử local. Chỉ hỏi khi có quyết định mới thực sự ảnh hưởng phạm vi hoặc cần quyền mới.

Không dùng mockup HTML để thay thế nghiệm thu native. Không triển khai monolith, viết lại backend, thay model hoặc làm thêm website công khai trong nhiệm vụ này.
