# Prompt cho Codex: màn chờ và 2 tab mới trong app Windows

Làm trong `E:\Projects\Freelance\LegalRAG`, nhánh hiện tại `feat/kiosk-idle-tabs`. Trả lời bằng tiếng Việt.

## Mục tiêu

App Windows có màn chờ giống demo đã duyệt trong `kiosk-demo/`, và 2 tab mới: **Thủ tục niêm yết**, **Video hướng dẫn**. Nhánh đã có sẵn màn chờ, trang admin và kho video từ trước. Sửa tiếp trên code đó, không viết lại.

Đọc trước:
1. `docs/superpowers/specs/2026-12-22-kiosk-idle-tabs-design.md` (thiết kế đã duyệt)
2. `AGENTS.md`, `desktop-app/README.md`
3. `kiosk-demo/board.js`, `config.js`, `styles.css`, `admin/` (giao diện chuẩn)
4. `admin-service/src/idle/`, `frontend/src/pages/IdleScreen/`, `frontend/src/pages/IdleSettingsPage/`, `frontend/src/services/idleScreenService.ts`
5. `desktop-app/MainForm.cs`, `MainForm.Idle.cs`, `IdlePolicy.cs`, `IdleSettingsSource.cs`, `NavigationPolicy.cs`, `SoftButton.cs`, `DesktopModeScript.cs`

## Không được đụng

- `kiosk-demo/`, `hcc-portal/`: chỉ đọc.
- `docker-compose.yml`, `prod/`, `CLAUDE.md`: đang có thay đổi riêng của người dùng.
- Logic chat, biểu mẫu, dọn dữ liệu và nội dung 4 tab cũ.
- Git: không tạo nhánh, không commit, không stash hay reset. Không kết nối server, không deploy.

## Phần 1: admin-service

1. Thêm `procedures` vào `IdleConfig`: `null` hoặc danh sách tối đa 200 mục `{id, name, group, url, selected, custom}`.
   - `null` nghĩa là admin chưa sửa, web dùng danh mục mặc định.
   - `url` bắt buộc là HTTPS có tên miền, không kèm tài khoản hay mật khẩu. `name` không rỗng, tối đa 160 ký tự. `group` thuộc `civil`, `certification`, `business`, `land`. `id` không trùng.
2. Bỏ `hidden_procedures` khỏi slide QR. Chưa có dữ liệu cũ cần chuyển.
3. `TAB_NAMES` có đủ 6 tab. Slide tính năng thêm `image`: rỗng, `chat`, `portal` hoặc `portal-full`.
4. Cấu hình mặc định theo thứ tự demo: QR 30 giây → video (`video_id` là `null`, tự bỏ qua cho tới khi admin chọn) → 3 slide tính năng, mỗi slide 12 giây. Nội dung và ảnh lấy theo `kiosk-demo/config.js`.
5. Thêm `GET /idle-screen/videos` công khai, chỉ trả `id`, `name`, `content_type`. Các API ghi vẫn cần đăng nhập như hiện tại.

## Phần 2: web

**Dữ liệu chung.** Một hàm duy nhất đổi cấu hình thành danh sách thủ tục đang bật. `procedures` là `null` thì lấy `hccCatalog.json`, bật 18 mục đầu theo `order`. Bảng QR trong màn chờ và tab niêm yết cùng dùng hàm này và cùng một component bảng.

**Màn chờ `/man-cho`.** Chỉnh giống demo:
- Đầu trang, tiêu đề "Bảng niêm yết thủ tục hành chính", dòng hướng dẫn quét mã, chân trang.
- 18 mã: 6×3 khi màn ngang, 3×6 khi màn dọc. Số lượng khác thì tự xếp sao cho không tràn, không cuộn.
- Vùng trắng quanh mã QR đủ 4 ô (hiện `QrCode.tsx` chỉ có 2).
- Đồng hồ góc phải dưới: "Tiếp theo: {tên slide} · {N} giây" và thanh chạy. Video dùng thời gian còn lại của video. Chỉ có 1 slide thì ẩn đồng hồ.
- Slide tính năng có ảnh. Chép 3 ảnh từ `kiosk-demo/assets/demo/` vào `frontend/public/idle/`. Không có ảnh thì dùng biểu tượng như hiện tại.
- Video lỗi hoặc đứng quá 8 giây thì sang slide kế.

**Trang `/niem-yet`.** Bảng QR đứng yên, không đồng hồ, không tự chuyển.
- Mỗi thẻ là link `target="_blank" rel="noopener noreferrer"`, bấm được cả thẻ, có trạng thái khi nhấn và khi focus.
- Mất kết nối thì dùng cấu hình đã lưu gần nhất; chưa có thì dùng danh mục mặc định.

**Trang `/video-huong-dan`.**
- Lưới thẻ video, chữ và vùng chạm đủ lớn cho màn cảm ứng. Chạm thẻ thì mở trình phát có tiếng, nút phát/dừng, thanh tua, toàn màn hình và nút "Quay lại danh sách".
- Phát hết thì đứng lại, không tự chạy video khác.
- Trang bị ẩn (người dùng đổi tab) thì dừng video.
- Có trạng thái đang tải, chưa có video, mất kết nối kèm nút Thử lại, và video không phát được.

Hai trang mới không có header hay menu web, không cuộn ngang, và tự cập nhật cấu hình khoảng 5 phút một lần. Lần cập nhật không được làm gián đoạn video đang phát.

**Trang admin `/admin/idle-screen`.**
- Thêm bảng thủ tục như demo: ô chọn, hình QR nhỏ, tên, nhóm, link, nút thêm, nút xóa cho mục tự thêm, bộ đếm "Đã chọn x/y". Dán link thì QR đổi ngay. Link không phải HTTPS thì báo lỗi và không cho lưu; link ngoài `dichvucong.gov.vn` thì chỉ cảnh báo.
- Ghi rõ danh sách này dùng cho cả màn chờ và tab Thủ tục niêm yết; video trong kho hiện ở tab Video hướng dẫn.
- Thêm đổi tên video (API đã có).
- "Xem trước" hiện bản đang sửa chưa lưu, đóng được bằng nút hoặc phím Esc.

## Phần 3: app Windows

1. Thêm 2 tab ở **cuối**, giữ nguyên chỉ số 0–3 vì nhiều chỗ dùng cứng `panes[1]`, `panes[2]`, `selected == 2`. URL tạo từ `ChatOrigin`, không thêm trường cấu hình. Dùng chung profile `internal` với Chat. Vẫn tạo tab khi cần.
2. Thêm 2 biểu tượng trong `SoftButton`, phím Ctrl+5 và Ctrl+6. Tên tab không bị cắt ở cửa sổ 900×640; được phép xuống 2 dòng khi hẹp. Cập nhật cả phép kiểm tra cắt chữ trong `MainForm.FullQa.cs` cho khớp.
3. Bấm thẻ ở `/niem-yet` thì mở trong tab Cổng Dịch vụ công. Chỉ áp dụng khi trang nguồn đúng `ChatOrigin` và đường dẫn `/niem-yet`, đích là HTTPS hợp lệ theo `CanNavigate` với `internalPane: false`. Link từ Chat và cổng cũ giữ hành vi hiện tại.
4. Đang phát video thì không hỏi và không vào màn chờ:
   - App tự hỏi trang bằng `ExecuteScriptAsync`, chỉ khi tab video đang được chọn và trang đúng origin. Không bật web messaging hay host objects.
   - Chỉ tính là đang phát khi `currentTime` thay đổi giữa hai lần hỏi. Video dừng, hết hoặc treo thì không tính.
   - Khi ngừng phát, đếm lại đủ số phút từ thời điểm đó.
   - Đặt phép tính này trong `IdlePolicy.cs` để test không cần giao diện.
5. `IdleSettingsSource`: chưa từng có cấu hình hợp lệ, kể cả bản lưu trên đĩa, thì dùng `IdleSettings.Off` thay cho `Default`.
6. Thêm tham số `--qa-idle`, chỉ hợp lệ cùng `--qa`, để bật màn chờ trong phiên QA với `--data-dir` riêng. `--qa` không kèm tham số này vẫn tắt màn chờ.
7. Vào màn chờ phải thoát chế độ toàn màn hình của video nếu còn, và 2 tab mới cũng được xóa như các tab khác. Chạm một lần thì về tab Văn bản thường gặp.

## Phần 4: chạy thử không cần Docker

Máy này không có Docker. Thêm `scripts/dev/idle-dev.py`: chạy router màn chờ thật trên `127.0.0.1`, cổng mặc định 18001, với DB trong bộ nhớ và video lưu trong thư mục tạm.
- Chỉ dùng cho phát triển, ghi rõ ở đầu tệp. Không sửa code sản xuất để phục vụ script này.
- API ghi của script phải chỉ nhận kết nối từ chính máy đó và chỉ cho phép origin của frontend dev.
- Ghi cách chạy cùng frontend (`VITE_ADMIN_SERVICE_URL`) và app vào README. Có cách nạp video mẫu `kiosk-demo/assets/demo/huong-dan-mau.webm`.

## Kiểm tra bắt buộc

Mốc trước khi sửa: `test:idle` 5/5, `test:portal` 11/11, `test:forms` 32/32, `admin-service/tests` 35/35, `tsc -b` đạt. `frontend/node_modules` đã cài. Python chạy qua `uv`.

- Chạy lại toàn bộ các lệnh trên cùng `npm run build` và ESLint cho tệp đã sửa.
- Thêm test cho: kiểm tra `procedures`, API video công khai, hàm chọn thủ tục dùng chung, chữ đồng hồ, luật mở link từ `/niem-yet` (gồm cả trường hợp phải chặn), luật video đang phát, `Off` khi chưa có cấu hình.
- App: `desktop-app/scripts/Build.ps1` và `dotnet run --project desktop-app/Tests/PolicyTests.csproj`. Cần .NET SDK 10.0.302. Nếu máy chưa có thì **không tự cài, không đổi `global.json`**; ghi NOT RUN và làm tiếp phần còn lại.
- Nếu xem được giao diện, kiểm tra `/man-cho`, `/niem-yet`, `/video-huong-dan` ở 1024×768, 1366×768, 1920×1080 và 1080×1920: không tràn, không cắt tên.
- Cập nhật `desktop-app/README.md`, `desktop-app/QA.md`, `admin-service/README.md`, và mục 2, 3, 4 của `docs/planning/HCC_DESKTOP_APP_HANDOFF.md` (4 tab thành 6 tab, có màn chờ trong app).

## Đạt khi người dùng thấy

1. App có 6 tab, 4 tab đầu y như cũ.
2. Thủ tục niêm yết hiện 18 mã; chạm một mã thì mở đúng thủ tục ở tab Cổng Dịch vụ công.
3. Video hướng dẫn phát có tiếng; xem video dài hơn thời gian chờ vẫn không bị cắt ngang.
4. Để yên thì hộp hỏi hiện, rồi tới màn chờ giống demo, có đồng hồ. Chạm thì về tab đầu, dữ liệu người trước đã mất.
5. Admin sửa thủ tục hoặc tải video một lần, cả màn chờ và 2 tab đều đổi theo.

## Báo cáo

Liệt kê tệp đã sửa, kết quả từng lệnh (PASS / FAIL / NOT RUN kèm lý do), điểm khác với prompt và việc còn lại. Không ghi PASS cho phần chưa chạy.
