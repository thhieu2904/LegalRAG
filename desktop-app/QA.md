# Biên bản QA local — 2026-10-08 (Asia/Saigon)

## Dọn thư mục ngoài — 01/12/2026

Chạy bộ policy bằng 'scripts/dev/cleanup-qa/qa.ps1 -Action test-policy' từ thư mục repo. Báo cáo riêng tại [artifacts/qa/cleanup/REPORT.md](artifacts/qa/cleanup/REPORT.md) ghi kết quả source, đóng gói và từng tiêu chí trên app Windows và web admin.

App **Trung tâm HCC Long Phú**, version 1.0.0. Đây là app C# thật, đã build/publish và chạy EXE trong phiên Windows; ảnh lấy từ cửa sổ native, không phải mockup HTML. Đã triển khai và nghiệm thu Desktop/shortcut/Chat trên server theo xác nhận của người dùng; chưa kết luận production-ready cho toàn bộ QR/giọng nói/Word/SSO.

## Source / build / đóng gói

| Kiểm tra | Kết quả | Bằng chứng / giới hạn |
| --- | --- | --- |
| SDK / NuGet | PASS | SDK 10.0.302; WebView2 1.0.4258.31, lockfile; .NET runtime self-contained 10.0.10, win-x64. |
| Build / publish EXE | PASS | Lần cuối 0 warning, 0 error; publish mới vào thư mục có timestamp, không ghi đè gói trước. |
| Build React | PASS | `npm.cmd run build` (tsc + Vite); còn cảnh báo chunk >500 kB của bundle hiện có. |
| Policy điều hướng | PASS | 16 kiểm tra source: link thủ tục đúng opener, giữ SSO riêng, chặn file/native protocol/loopback/IP ngoài phạm vi. Không phải kiểm thử đăng nhập. |
| Regression portal | PASS | `npm.cmd run test:portal`: 11/11; tên route/tab hiện có không thay. |
| Diff | PASS | `git diff --check`; những file frontend/nghiên cứu/BAT/Docker không thuộc thay đổi này được giữ nguyên, không commit/push. |
| Logo / icon | PASS | Logo JPG copy nguyên byte; ICO 7 kích thước, embedded resource/icon EXE; icon thấy trên title bar native. |
| Shortcut trong workspace | PASS | `.lnk` trỏ đúng EXE release local, icon `EXE,0`, WorkingDirectory đúng và WindowStyle=3. Desktop thật chưa ghi. |
| Profile QA / gói sạch | PASS | Profile nằm riêng `desktop-app/artifacts/qa/`; gói phát hành chỉ lấy publish/config/scripts/docs được chỉ định. |

## UI native / điều hướng web

Máy đã dùng **WebView2 Evergreen Runtime 154.0.4258.62**, **DPI 120 (125%)**. Đã quan sát cửa sổ phóng to 2578×1398 (kích thước Form gồm viền), khôi phục 1200×800 và trạng thái thu nhỏ. DPI khác và màn hình khác: **NOT RUN**. Phiên QA có tùy chọn `--qa-size 900 640`; không dùng tùy chọn này cho chạy thường. Chưa có ảnh nghiệm thu độc lập cho mức tối thiểu 900×640 sau chỉnh giao diện; cần kiểm tra khi người dùng rảnh thao tác trên máy.

| Kiểm tra | Kết quả | Bằng chứng / giới hạn |
| --- | --- | --- |
| Mở phóng to, tên/icon | PASS | `01-start-maximized.png`, `09-refined-tabs.png`; title đúng tên, nút thu nhỏ/khôi phục/đóng có sẵn. |
| Bốn tên tab / khung app | PASS | Đúng thứ tự: Văn bản thường gặp, Cổng Dịch vụ công, Chat AI, Tra cứu hồ sơ. Không URL/address bar hoặc tab giả trình duyệt. |
| UI sau phản hồi | PASS tại kích thước đã quan sát | Tab native bo góc, icon, font rõ hơn, hover/focus; ảnh 09–11. Chữ được vẽ một dòng và tự giảm khi hẹp. Bản Chat cuối giữ màu/nội dung gần web gốc; chỉ CSS trong desktop mode. |
| Co cửa sổ | PASS ở cửa sổ 1200×800 | Bốn nhãn đầy đủ. Bản nút mặc định trước đó bị cắt nhãn ở 820 px; đã thay bằng renderer thích ứng, nâng giới hạn lên 900×640. Render tối thiểu bản cuối: NOT RUN, không lấy ảnh bản trước làm bằng chứng đạt. |
| Tải lười / giữ WebView | PASS | Ban đầu chỉ tab đầu initialized; từng tab mới có instance riêng; đổi tab không gọi Navigate lại. DVC tab 2/4 dùng cùng profile, khác WebView. |
| Portal production | PASS | URL `?desktop=1`, 20 link thật trong accessibility tree; không header lớn / navigation HCC lặp. |
| Tìm kiếm / lọc | PASS | `khai sinh` → 2/20, nhóm Chứng thực → 5/20; `02-search.png`, `07-filter.png`. |
| Thủ tục → tab 2 | PASS | Link Đăng ký khai sinh giữ formalityId/formalityCaseId gốc, chọn tab Cổng DVC và tải trang chính trong WebView. `03-procedure-tab2.png`, metadata QA. Không mở Chrome. |
| Cổng / Tra cứu | PASS cho tải trang | Trang nguồn DVC và `/tra-cuu-ho-so` tải thật. `05-dossier-source.png`. Không nộp hồ sơ, gửi mã hồ sơ, captcha, thanh toán hoặc dữ liệu thật. |
| Chat desktop mode | PASS | Frontend 3006, `/chat?desktop=1`; DOM ghi nhận header/nav/footer web bằng 0. Không header/tab web lặp. |
| Backend chưa sẵn sàng | PASS cho trạng thái lỗi | Query/form/storage form-dev 18002/18015/18010 không trả lời health trong kiểm tra. App mở frontend và hiện “Chat AI chưa kết nối” + Thử lại; không tự start/sửa Docker. |
| Bản nháp Chat | PASS | Nhập văn bản QA không gửi, đổi sang Tra cứu rồi quay lại còn nguyên. `06-chat-draft-retained.png`. Chỉ là nháp trong WebView còn sống. |
| Chat → form / nháp form | NOT RUN end-to-end | MainLayout dùng query + sessionStorage giữ desktop mode qua route/reload; luồng form và navigate hiện có giữ nguyên. Backend không sẵn sàng nên chưa kiểm tra mẫu/nháp thật trong app. |
| Back | NOT RUN nghiệm thu đầy đủ | Có nút theo CanGoBack/GoBack của từng instance; không gọi kiểm thử source là bằng chứng thao tác end-to-end. |
| Popup / SSO | NOT RUN thực tế | Code dùng deferral, same environment/profile và NewWindow; không ép login thành tab 2. Đăng nhập phải do người dùng kiểm tra. |
| Thiếu runtime / lỗi HTTP | SOURCE ONLY | Có thông báo và Thử lại; không tự cài runtime. Máy này đã có runtime nên không giả kết quả kiểm thử thiếu runtime. |
| TLS / xác thực | SOURCE ONLY | Giữ built-in error page của runtime cho lỗi certificate/authentication; không bypass TLS hoặc che trang đăng nhập bằng lỗi tải chung. |

## API / thiết bị / Word / server

| Kiểm tra | Kết quả | Bước còn lại |
| --- | --- | --- |
| Chat RAG/model | NOT RUN | Cần backend đúng cấu hình đang sẵn sàng; chưa gửi câu hỏi tới model. |
| QR upload giả | NOT RUN trong app | Cần endpoint QR local thật, dùng fixture QR giả. |
| Camera / capture / decoder | NOT RUN | Cần camera sống, thao tác người dùng cho quyền đúng origin và kiểm tra frame + response riêng. |
| Mic feature detection | PASS, giới hạn | SpeechRecognition/getUserMedia là function, secure context true trong đúng WebView2 runtime; không chứng minh nhận giọng nói. |
| Mic tiếng Việt → ô form | NOT RUN | Cần người nói/mic và mẫu thật; không giả event hoặc tự chấp thuận quyền. |
| Word / hộp thoại lưu / marker | NOT RUN end-to-end | Code DownloadStarting dùng SaveFileDialog, chỉ ghi đích người dùng chọn. Cần dịch vụ render/fill thật và kiểm tra DOCX tải ra. Không sửa template/DB/MinIO. |
| Shortcut trên Desktop thật | NOT RUN | Chỉ kiểm thử `.lnk` ở Desktop giả trong workspace; việc ghi Desktop thật cần bước cài được duyệt và đúng người dùng. |
| Server / cổng 3000 / ổ D | PASS | Kết nối Tailscale/OpenSSH ghim host key. Windows 11 Pro x64, Explorer Session 1, Runtime 154.0.4258.62. Cài `D:\LegalRAG-Desktop`, kiểm tra SHA-256. |
| Frontend server desktop mode | PASS trong app | Client áp dụng CSS có guard origin/query/route cho frontend cũ; header HCC web nhìn thấy bằng 0. Không thay frontend container hoặc source server. |

## Bằng chứng và tiếp tục

Ảnh/metadata ở `desktop-app/artifacts/qa/evidence/`, các profile QA có `qa-state.json`; `dom-inspection.json` chỉ ghi số lượng DOM/capability, không ghi câu hỏi, transcript, CCCD hoặc nội dung form. Các ảnh 01–08 thuộc lần kiểm tra hành vi trước tinh chỉnh; 09–11 là native sau tinh chỉnh. Ảnh 12–13 được chụp từ EXE gói cuối, chế độ chạy thường không debug; Chat cuối giữ màu web gốc và ô nhập gọn hơn. Ảnh Chat đỏ ở lần tinh chỉnh đầu không phải màu Chat cuối. Ảnh 14 bị loại vì công cụ bắt hình nền khi app mất foreground, không dùng làm bằng chứng app.

Gói local/server có SHA256SUMS. Gói app không chứa frontend/server secrets. Source desktop mode của frontend được chuẩn bị riêng; không dùng file dist build theo giả định thay cho contract image/server thật.

## Nghiệm thu server — 2026-10-08

- Người dùng đã xác nhận triển khai server và duyệt task QA một lần. Task có `InteractiveToken`, quyền thường, không có trigger đăng nhập/lịch; đã xóa sau QA. Không tạo service/tray/autostart.
- Shortcut `Trung tâm HCC Long Phú.lnk` nằm trên Desktop của Admin, trỏ `D:\LegalRAG-Desktop\HccLongPhu.exe`, icon `EXE,0`, WindowStyle=3. Đã mở shortcut thật trong Session 1; Arguments cuối bằng rỗng.
- Ảnh thật chụp từ màn hình server 1920×1080, DPI 96 (100%), không phải hình ghép hoặc DOM mockup. Ba ảnh yêu cầu ở `artifacts/server-evidence/final/`: `01-server-desktop-shortcut.png`, `02-server-app-from-shortcut.png`, `03-server-chat-with-answer.png`. Có thêm ảnh câu hỏi `03-server-chat-question.png` vì lịch sử có bước chọn văn bản.
- Portal production đủ 20 mục; native bốn tab giữ đúng tên/thứ tự; Chat dùng localhost:3000, không header HCC/navigation web lặp. Backend query localhost:8002 healthy, embedding/vector/LLM ok.
- Câu hỏi QA công khai: “Đăng ký khai sinh cho người đã có hồ sơ, giấy tờ cá nhân cần những giấy tờ gì?”. Gửi qua UI frontend thật, chọn văn bản thật khi có clarification; trả lời 686 ký tự, 1 nguồn, 6,1 giây ở lượt ảnh cuối. Một lượt trước cũng đạt 1.769 ký tự/1 nguồn/12,8 giây. Chỉ nghiệm thu hoạt động, không đánh giá đúng pháp lý của câu trả lời.
- Đối chiếu sau QA: 11/11 container giữ ID/image/start time, 6/6 hash Compose/env/BAT/launcher giữ nguyên, 12/12 shortcut cũ giữ hash. Không restart/build Docker, sửa DB/MinIO/model hoặc dữ liệu hồ sơ.
- QR/camera/mic/Word/SSO server: NOT RUN; không suy từ lượt Chat sang các chức năng đó. Source/build vẫn 0 warning/0 error và 16 policy checks đạt.

## Kiểm thử server mở rộng sau nghiệm thu shortcut

Ngày 2026-10-08, theo yêu cầu kiểm tra toàn luồng trước khi người dùng xem lại. Bộ QA chạy trong EXE thật, phiên Windows Session 1, WebView2 154.0.4258.62, DPI 96. Dữ liệu form/QR hoàn toàn giả. Phiên shadow với profile riêng đạt **15 PASS, 0 FAIL, 4 NOT RUN**, 48,2 giây; không dừng frontend/backend thật. Kết quả mở rộng này thay thế các trạng thái NOT RUN tương ứng ở phần smoke test trước.

| Kiểm tra | Kết quả / bằng chứng |
| --- | --- |
| Cửa sổ/tab ở 900×640, minimize/maximize, tải lười | PASS: ban đầu 1 WebView; bốn nhãn không cắt, ảnh `01-native-minimum.png`, `02-native-maximized.png`. |
| Portal production/tìm kiếm/lọc/rỗng/reset | PASS: 20 → tìm kiếm 2 → nhóm Chứng thực 5 → rỗng → reset 20. |
| Thủ tục → native tab 2, DVC Home/Back, Tra cứu | PASS: giữ tham số nguồn, không popup ngoài, trang tra cứu thật; không gửi hồ sơ/captcha. |
| Nháp chat, tìm kiếm portal, form khi đổi tab | PASS: giữ instance và dữ liệu; cả 4 WebView đã khởi tạo. |
| Chat thật → nguồn/form thật | PASS: gửi câu hỏi công khai, chọn văn bản “01. Đăng ký khai sinh”, nhận trả lời có nguồn rồi mở form. Không đánh giá đúng pháp lý của nội dung. |
| QR ảnh qua UI/backend | PASS: fixture QR giả được đọc qua file input của frontend; điền 3 ô còn trống, giữ ô tên đã sửa. |
| Form 37 ô | PASS: chỉnh từng ô qua editor thật; không sửa template/MinIO/DB. |
| Word: hủy, tải lại, chọn nơi lưu, DOCX trên đĩa | PASS: hộp `Lưu tệp` native hiện đúng; hủy không tạo file; tải lại hoàn tất. DOCX chứa tên/CCCD/địa chỉ giả và không còn marker form/scan. |
| Popup/opener và reload desktop mode | PASS: popup giữ `window.opener`; reload form không đưa header web trở lại. Chưa đăng nhập SSO. |
| Backend chưa sẵn sàng/Thử lại/phục hồi | PASS với health QA loopback 503 → 200, nháp giữ nguyên; không dừng backend thật. |
| Frontend không mở được/Thử lại | PASS trên port QA trống: native lỗi rõ, nút Thử lại, không crash toàn app. |
| Camera/mic capability | PASS giới hạn: 1 video input, 1 audio input, secure context; getUserMedia/SpeechRecognition có trong đúng runtime. |

`DownloadStarting` đã sửa để lấy deferral và mở modal sau callback WebView2, tránh reentrancy theo Microsoft. Bài QA tải Word dùng mouse input trong WebView, không `click()` giả user activation và không tự cấp quyền tải nhiều tệp. Camera/mic vẫn xin quyền runtime như trước.

**NOT RUN:** camera sống đọc QR vật lý, tiếng Việt thực tế → ô form, login/SSO/OTP và giao dịch DVC, in giấy. Không tự cấp quyền hay giả recognition event. Windows nhìn thấy USB Camera/audio không chứng minh các đường này đạt.

**Bố cục Word native chưa nghiệm thu:** `render_docx.py` không có LibreOffice bundled trên Windows. Đã thử mở chỉ đọc DOCX giả bằng Word sẵn trên server để xuất PDF, nhưng COM không hoàn tất; đã dọn đúng worker và Word automation của QA. Chưa có PDF/ảnh trang Word để kết luận bố cục in đạt. Download, dialog và nội dung DOCX là PASS riêng.

Bằng chứng máy: `artifacts/server-full-qa-20261008/run2/full-qa-complete.json`, ảnh cùng thư mục và `hcc-qa-filled.docx` (dữ liệu giả). Báo cáo triển khai/đối chiếu bản cài sau cập nhật lưu riêng trong `docs/operations.local/desktop-full-qa-20261008/REPORT.md`.

## Màn chờ (chưa chạy trên Windows)

Viết ngày 2026-12-09 trên cloud, **chưa build**: cloud không tải được .NET SDK. Cần chạy trên máy Windows:

1. `dotnet run --project desktop-app/Tests/PolicyTests.csproj` (có thêm kiểm tra `Idle:` và `Idle source:`).
2. Build app, đặt `AdminApiUrl` trỏ admin-service, trang admin Màn chờ đặt 1 phút.
3. Đăng nhập Cổng DVC, gõ nháp chat, mở form → để yên 1 phút → hộp hỏi hiện, chạm để ở lại → để yên tiếp hết đếm ngược → màn chờ hiện, video tự phát.
4. Chạm một lần → về tab Văn bản thường gặp; mở lại DVC phải chưa đăng nhập, chat trống, form trống; giọng đọc đã chọn còn giữ.
5. Mở hộp Lưu tệp Word rồi để yên: không được hỏi/xóa khi hộp còn mở.

## Màn chờ và hai tab mới · 2026-12-22

Nhánh `feat/kiosk-idle-tabs`. Kiểm thử web và API chạy trên loopback với Vite, Edge headless và router thật. API dev dùng DB trong bộ nhớ và video trong thư mục tạm.

| Lệnh hoặc kiểm tra | Kết quả |
| --- | --- |
| `npm run test:idle` | **PASS** 7/7. Mốc trước sửa 5/5. |
| `npm run test:portal` | **PASS** 11/11. |
| `npm run test:forms` | **PASS** 32/32. |
| `uv run --with-requirements requirements.txt python -m pytest -q` trong `admin-service` | **PASS** 37/37. Mốc 35/35 xác nhận lại từ bản lưu HEAD. |
| `tsc -b` | **PASS**. |
| `npm run build` | **PASS**. Vite cảnh báo có gói JavaScript lớn hơn 500 kB. |
| ESLint trên các tệp JS/TS đã sửa | **PASS**. |
| `scripts/dev/idle-dev.py --sample-video` | **PASS**. API ghi chặn origin sai hoặc thiếu origin và yêu cầu đăng nhập. Video mẫu trả Range 206. |
| Edge, ba trang tại 1024×768, 1366×768, 1920×1080 và 1080×1920 | **PASS** 12/12 lượt bố cục. Hai bảng hiện 18 mục, không tràn hoặc cắt tên. |
| Giải mã ảnh chụp QR | **PASS** 144/144 lượt, khớp toàn bộ URL của 18 mục x 2 bảng x 4 kích thước. |
| Admin và màn chờ trên Edge | **PASS** xem trước bản nháp và đóng bằng Esc, chặn URL HTTP, cảnh báo tên miền ngoài, lưu danh mục, đổi tên video, cache và cảnh báo mất mạng, Thử lại và bỏ qua video đứng sau 8 giây. |
| Trình phát hướng dẫn trên Edge | **PASS** phát, tua tới cuối và dừng, giữ phần tử video khi danh sách tự nạp lại, dừng khi nhận sự kiện trang bị ẩn. Chu kỳ nạp lại được rút ngắn trong phép thử trình duyệt. |
| Tải lên và phát WebM có âm thanh trên Edge | **PASS** dữ liệu Opus được giải mã, trình phát ở trạng thái bật tiếng. **NOT RUN** nghe qua loa và phát trong WebView2. |
| `desktop-app/scripts/Build.ps1` | **NOT RUN**. Máy thiếu SDK .NET 10.0.302. |
| `dotnet run --project desktop-app/Tests/PolicyTests.csproj` | **NOT RUN**. Máy thiếu SDK .NET 10.0.302. |
| WinForms/WebView2 thực tế | **NOT RUN**. Còn kiểm tra nhãn sáu tab ở 900×640, Ctrl+5/6, mở thẻ niêm yết vào Cổng Dịch vụ công, phát dài hơn thời gian chờ, toàn màn hình, xóa phiên và một chạm quay về tab đầu. |
| Postgres, MinIO và triển khai server | **NOT RUN**. Phiên này chỉ dùng môi trường local không Docker. |

[Kết quả Edge](artifacts/idle-tabs-qa/result.json), [kết quả WebM có âm thanh](artifacts/idle-tabs-qa/result-audio.json), [kết quả giải mã QR](artifacts/idle-tabs-qa/qr-decode.json), [màn chờ 1024×768](artifacts/idle-tabs-qa/man-cho-1024x768.png), [niêm yết 1080×1920](artifacts/idle-tabs-qa/niem-yet-1080x1920.png).

### Tệp thay đổi

- `admin-service/src/idle/models.py`, `admin-service/src/idle/router.py`, `admin-service/tests/test_idle_screen.py`, `admin-service/README.md`.
- `frontend/src/app/router.tsx`, `frontend/src/services/idleScreenService.ts`, `frontend/scripts/test-idle-screen.cjs`.
- Trong `frontend/src/pages/IdleScreen/`, `IdleScreen.tsx`, `IdleScreenPage.tsx`, `IdleScreen.module.css`, `QrCode.tsx`, `slides.ts`, `ProcedureBoard.tsx`, `ProcedureBoardPage.tsx`, `GuideVideosPage.tsx` và `usePublicIdle.ts`.
- Trong `frontend/src/pages/IdleSettingsPage/`, `IdleSettingsPage.tsx` và `IdleSettingsPage.module.css`. Ba ảnh `chat.jpg`, `portal.jpg` và `portal-full.jpg` ở `frontend/public/idle/`.
- Trong `desktop-app/`, `AppConfig.cs`, `BrowserPane.cs`, `IdlePolicy.cs`, `IdleSettingsSource.cs`, `MainForm.cs`, `MainForm.FullQa.cs`, `MainForm.GuideVideo.cs`, `MainForm.Idle.cs`, `NavigationPolicy.cs`, `SoftButton.cs`, `Tests/IdleTests.cs`, `Tests/Program.cs`, `README.md` và `QA.md`.
- `scripts/dev/idle-dev.py`, `docs/planning/HCC_DESKTOP_APP_HANDOFF.md`.

Mã QR dùng mức sửa lỗi M và URL giới hạn 2.000 byte UTF-8. Khi mất mạng và chưa có cấu hình cache, màn chờ dùng bảng QR mặc định. Máy phát triển truy cập trang admin bằng mật khẩu tạm sinh theo tiến trình.

### Review và chạy app thật trên máy phát triển · 2026-12-22

Máy không có SDK .NET 10, nên app được biên dịch bằng Roslyn có sẵn trong PowerShell 7.7 (.NET 11) và chạy bằng WebView2 159 với profile QA riêng. Kết quả này **không thay cho** `Build.ps1` với SDK 10.0.302.

Đã sửa khi review:

- `MainForm.cs` gọi `WebView2.AcceleratorKeyPressed`, sự kiện không công khai ở bản WinForms, nên không biên dịch được. Đổi sang `KeyDown`.
- `LastInput()` dùng `GetTickCount`, cùng đồng hồ với `GetLastInputInfo`. Trên .NET 11 `Environment.TickCount` không tính thời gian máy ngủ, làm hộp hỏi hiện ngay.
- Chiều cao hàng tab theo tỉ lệ màn hình. Trước đó tên tab bị cắt ở 900×640 khi Windows phóng 125%.
- Mã QR dùng hết chỗ trống trong thẻ; trang niêm yết bỏ dải thương hiệu trùng với app; trình phát vừa chiều cao cửa sổ.

| Kiểm tra | Kết quả |
| --- | --- |
| Biên dịch app và test | **PASS**, 0 lỗi |
| PolicyTests | **PASS** 247. Symlink **NOT RUN**. `TEMP` phải nằm ngoài `AppData` |
| Sáu nhãn ở 900×640, 125% | **PASS** sau khi sửa |
| Chạm thẻ QR | **PASS**, mở đúng địa chỉ trong tab Cổng Dịch vụ công |
| Giải mã QR trong app, cửa sổ 1920×1080 | **PASS** 18/18. Cửa sổ 1366×768 chỉ đọc được 3/18, 900×640 đọc 0/18 vì mã quá nhỏ |
| Đổi tab khi đang phát | **PASS**, video dừng |
| Toàn màn hình | **PASS** ở bản nháp có đưa tiêu điểm vào khung video. Chưa thử bằng ngón tay |
| Video dài hơn hạn chờ, hỏi, xóa phiên, chạm về tab đầu | **PASS** ở bản nháp dùng bộ đếm chạm giả lập và hạn chờ 20 giây. Nháp chat, localStorage, sessionStorage và cookie của Chat và Cổng DVC đều mất |
| Màn chờ tự hiện theo `GetLastInputInfo` thật | **PASS** |
| Ctrl+5, Ctrl+6, nghe qua loa, cảm ứng, đăng nhập DVC thật | **NOT RUN** |
