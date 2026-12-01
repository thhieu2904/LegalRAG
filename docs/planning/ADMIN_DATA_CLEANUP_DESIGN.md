# Thiết kế tab "Dọn dữ liệu" của admin

Ngày 30/11/2026. Trạng thái: **các điểm chính đã chốt với người dùng**. Phần web đã xong và thử local; app C# (mục 11) đã viết và thử local ngày 01/12/2026; chưa triển khai server. Mục ghi "(Claude đề xuất)" là lựa chọn của Claude, chưa được người dùng chốt riêng.

## 1. Mục đích

Máy HCC dùng chung cho người dân. Thay vì đóng băng ổ cứng, hệ thống cho phép lưu rồi tự xóa hẳn. Admin cấu hình trong một tab và xem lại nhật ký đầy đủ. Việc xóa không hỏi lại và không hiện gì trên màn hình người dân.

### Trong phạm vi

1. **Form trong hệ thống**: danh sách, xem, xóa tay, tự xóa theo giờ.
2. **Thư mục bên ngoài**: một đường dẫn trên máy HCC, ví dụ nơi phần mềm máy quét lưu bản sao. App C# xóa theo giờ.
3. **Tùy chọn thêm, thu gọn sẵn**: xóa lịch sử chat (session và log chat cùng lúc), cấu hình riêng.

### Ngoài phạm vi

- Khóa thư mục lưu Word trong app (người dùng đồng ý mockup không có phần này).
- Xem PDF văn bản tham khảo, công tắc "Không lưu", mẫu Word gốc `forms/`, PDF `documents/`.
- Khóa các cổng Docker. Việc này có thẻ rà soát riêng.
- Thay đổi dữ liệu hiện có trên server. Bản phát hành không tự xóa gì khi chưa bật lịch.

### Không được xảy ra

- Xóa tệp ngoài thư mục đã chọn, hoặc đối tượng MinIO ngoài `user_forms/`.
- Xóa xong mà không có nhật ký.
- Trộn phiên chat của hai người dân sau khi dọn.

## 2. Hiện trạng đã kiểm tra

- Trang `/admin/user-forms` có tìm kiếm và xóa từng tệp; chưa có sắp xếp, phân trang, chọn nhiều, xem trước, hẹn giờ.
- Từ commit `0068d25` (06/10/2026), giao diện không gọi `/forms/save`. Kho `user_forms/` trên server còn 30 tệp (đếm ngày 30/11). Chưa có luồng nào trên giao diện tạo thêm tệp ở đây.
- MinIO và Postgres dùng volume Docker, không mount thư mục Windows. Xóa qua API MinIO sẽ xóa tệp trong volume; không xóa trực tiếp trong volume.
- `/admin/*` yêu cầu JWT. Code có khóa JWT mặc định khi `JWT_SECRET_KEY` trống. Khi triển khai phải đặt khóa riêng (mục 8).
- Container admin chạy giờ UTC. Repo không có cơ chế migration.
- `query_logs.session_id` tham chiếu `query_sessions`, không cascade: phải xóa log trước session.
- `query-service` lấy số phiên lớn nhất trong ngày từ `query_logs` khi khởi động (`query-service/src/main.py`, khoảng dòng 657). Xóa log rồi khởi động lại có thể cấp lại số phiên đã dùng.
- Trang Tổng quan đếm từ `query_logs`. `log_query` không ghi `collection_routed`.
- `admin-service` trên server: `user_forms.py` khớp repo (khác kiểu xuống dòng); `main.py` khác nội dung so với repo. Chưa xem khác chỗ nào.

## 3. Các cách đã cân nhắc

| Cách | Được | Mất |
|---|---|---|
| **Web admin cấu hình, app C# xóa thư mục ngoài** (đã chọn) | Một chỗ cấu hình, dùng lại đăng nhập admin | Sửa frontend, admin, query và app |
| Cấu hình trong app | Có hộp thoại chọn thư mục | Hai nơi cấu hình, thêm mật khẩu riêng |
| Task Scheduler | App tắt vẫn chạy | Không có giao diện, nhật ký tách rời |

WebView2 không nhận lệnh xóa. App gọi API `admin-service` qua loopback; giữ `IsWebMessageEnabled=false` và `AreHostObjectsAllowed=false`.

```text
Tab admin -> admin-service + Postgres <- app C# (hỏi mỗi 30 giây)
                  |                            |
         xóa MinIO, session, log      xóa tệp ở thư mục ngoài
```

## 4. Điều người dùng thấy

Thay mục **Biểu mẫu đã điền** ở menu bằng **Dọn dữ liệu** (`/admin/cleanup`); `/admin/user-forms` chuyển hướng sang đó. Giữ màu và thành phần của admin hiện có. Bố cục theo mockup đã duyệt ngày 30/11: hai khối xếp dọc, dưới cùng là phần thu gọn.

### Khối 1. Form trong hệ thống

- Bảng: tên tệp, phiên, dung lượng, ngày tạo. Tìm theo tên hoặc phiên; sắp xếp từng cột; 20 dòng mỗi trang; chọn từng dòng hoặc cả trang.
- Liệt kê mọi tệp trong `user_forms/`, không phân biệt ai tạo, kể cả tệp không phải `.docx`.
- **Xem**: hiện nội dung `.docx`. Tệp khác báo "Không xem trước được" và vẫn xóa được.
- **Xóa** và **Xóa đã chọn**: chạy ngay, không hộp xác nhận.
- **Tự xóa hằng ngày lúc**: bật/tắt, nhiều giờ. Đến giờ xóa toàn bộ `user_forms/`.

### Khối 2. Thư mục bên ngoài

- Một ô đường dẫn, nút **Kiểm tra và lưu**. Người dùng dán đường dẫn vì trình duyệt không cung cấp đường dẫn đầy đủ.
- Đường dẫn bị chặn: báo đỏ, không lưu. Đường dẫn hợp lệ: báo vàng "Mọi tệp trong ... sẽ bị xóa vĩnh viễn theo lịch", rồi hiện một trong các trạng thái: "Đang chờ app kiểm tra", "Hợp lệ, có N tệp", "Không dùng được: lý do".
- Tự xóa theo giờ, tùy chọn gồm thư mục con, nút **Xóa ngay**.
- Hiện app đang kết nối hay lần cuối kết nối lúc nào. App tắt thì **Xóa ngay** báo "Sẽ chạy khi mở app".

### Tùy chọn thêm: lịch sử chat

Thu gọn sẵn. **Một** mục "Lịch sử chat" gồm cả session và log chat: hiện số phiên, số câu hỏi, bật/tắt, danh sách giờ tự xóa và nút **Xóa ngay**. Không hiện nội dung chat.

- Xóa mọi phiên không còn dùng cùng toàn bộ câu hỏi, câu trả lời của các phiên đó, và cả log không gắn phiên.
- "Không còn dùng" nghĩa là lần truy cập gần nhất đã quá 30 phút. Phiên đang dùng được giữ cả bìa lẫn nội dung.
- Không giữ lại số lượt hỏi. Giao diện ghi sẵn: "Thống kê lượt hỏi ở Tổng quan sẽ giảm theo".

### Nhật ký

Mỗi khối có nhật ký riêng, 20 dòng mỗi trang, mới nhất trước: thời gian (giờ Việt Nam), tự động hay admin, kết quả, **đầy đủ tên tệp và đường dẫn**, lý do nếu bỏ qua hoặc lỗi. Lịch sử chat ghi mã phiên và số câu hỏi đã xóa của phiên đó, không chép nội dung chat. Mỗi lần chạy có dòng tổng kết. Nhật ký tự xóa sau 90 ngày (Claude đề xuất) vì tên tệp có thể chứa số căn cước.

## 5. Quy tắc xóa

### Lịch

- Giờ Việt Nam, dùng UTC+7 cố định.
- Server tạo một lượt chạy cho mỗi mốc giờ. Cặp (khối, mốc) là duy nhất nên không chạy trùng.
- Khối 1 và tùy chọn thêm chạy trong `admin-service`. Nếu dịch vụ tắt lúc đến giờ, chạy bù mốc gần nhất khi bật lại.
- Khối 2: app nhận lượt gần nhất đang chờ; các lượt cũ hơn được đánh dấu đã gộp. Vì vậy app tắt lỡ giờ sẽ xóa bù một lần khi mở.
- Sửa cấu hình không làm chạy bù các mốc trước lúc lưu. Tắt lịch hủy lượt đang chờ chưa nhận.

### Form trong MinIO

- Chỉ nhận đường dẫn bắt đầu bằng `user_forms/`, không có `..`, không rỗng sau tiền tố.
- Xóa qua storage-service, kiểm tra lại không còn trong danh sách, xóa dòng `form_submissions` cùng đường dẫn, rồi ghi nhật ký. Nếu storage không trả lời được, ghi lỗi; không coi danh sách lỗi là rỗng.
- Trước phát hành, kiểm tra bucket không bật versioning. Nếu bật thì xóa chưa phải vĩnh viễn: dừng và báo.

### Thư mục ngoài

- Xóa bằng `File.Delete`, không qua Thùng rác. Đây là xóa ở mức hệ điều hành, không phải ghi đè chống khôi phục chuyên dụng.
- Chỉ xóa tệp. Giữ thư mục đã chọn và mọi thư mục con.
- Bỏ qua và ghi lý do: tệp đang mở (không mở độc quyền được), tệp tạo hoặc sửa dưới 10 phút, symlink/junction, `desktop.ini`, `Thumbs.db`. Không đi vào thư mục là junction hoặc symlink.
- Tệp chỉ đọc: bỏ thuộc tính rồi xóa. Lỗi một tệp không dừng các tệp còn lại.
- App kiểm tra lại đường dẫn trước **mỗi** lượt chạy.

### Đường dẫn bị chặn

Áp dụng sau khi chuẩn hóa, không phân biệt hoa thường, kiểm tra cả đường dẫn thật phía sau liên kết:

- Không phải dạng `X:\...`; đường dẫn mạng `\\...`; ổ mạng; gốc ổ đĩa; có `..`.
- Chính nó hoặc nằm trong: Windows, Program Files, Program Files (x86), ProgramData, AppData, thư mục cài app, `D:\LegalRAG`, `D:\LegalRAG-source`, `D:\LegalRAG-Desktop`, thư mục dữ liệu Docker, `.ssh`, `.git`.
- Chính nó là: `Users`, thư mục hồ sơ người dùng, Desktop, Documents, Downloads, Pictures, Videos, Music.
- Là thư mục cha của bất kỳ mục nào ở trên.
- **Được phép** thư mục con của Documents, Pictures, Downloads (Claude đề xuất), vì máy quét thường lưu ở đó. Mockup chặn toàn bộ `Users`; quy tắc này thay mockup.
- Nằm trong OneDrive: cho lưu, cảnh báo thêm là bản trên cloud cũng có thể bị xóa.

### Lịch sử chat

- Trong một giao dịch: xóa log trước, xóa session sau, ghi nhật ký. Lỗi giữa chừng thì không xóa gì.
- Không lưu số đếm cho Tổng quan. Biểu đồ, tổng lượt hỏi và "Truy vấn gần đây" chỉ còn dữ liệu chưa xóa; trang vẫn mở bình thường khi không còn dòng nào.
- Chỉ giữ số phiên lớn nhất của từng ngày để không cấp lại số cũ. `query-service` khi khởi động lấy giá trị lớn nhất giữa số này, `query_logs` và `query_sessions`.
- `query-service` ngừng in câu hỏi ra log container; thay bằng độ dài. Log container cũ không bị đụng.

## 6. Các phần phải làm

### admin-service

- Router và bộ lịch mới, không nhồi vào `main.py`. Chỉ thêm vào `main.py` phần đăng ký router và khởi động/dừng bộ lịch.
- Tạo bảng bằng `CREATE TABLE IF NOT EXISTS` khi khởi động. Lỗi tạo bảng thì tắt tính năng và ghi lỗi, các API cũ vẫn chạy.

| Bảng | Nội dung |
|---|---|
| `cleanup_settings` | khối, bật/tắt, danh sách giờ, tùy chọn, số phiên bản cấu hình |
| `cleanup_runs` | khối, mốc giờ, nguồn, trạng thái, tổng kết; duy nhất theo (khối, mốc) |
| `cleanup_log` | mã dòng duy nhất, lượt chạy, đường dẫn, kết quả, lý do, thời gian |
| `cleanup_agent` | lần kết nối cuối, kết quả kiểm tra đường dẫn |
| `cleanup_session_mark` | ngày, số phiên lớn nhất đã cấp |

| API | Dùng cho |
|---|---|
| `GET/PUT /admin/cleanup/settings[/{khối}]` | đọc và lưu cấu hình |
| `GET /admin/cleanup/forms` | phân trang, tìm, sắp xếp phía server |
| `GET /admin/cleanup/forms/preview` | xem form, qua form-service `/render` |
| `POST /admin/cleanup/forms/delete` | xóa một hoặc nhiều |
| `POST /admin/cleanup/run/{khối}` | Xóa ngay |
| `GET /admin/cleanup/logs` | nhật ký có phân trang |
| `/cleanup-agent/*` | app báo kết nối, nhận lượt chạy, gửi kết quả |

- `/cleanup-agent/*` yêu cầu mã kết nối của app, lấy từ biến môi trường `CLEANUP_AGENT_KEY`. Biến trống thì tắt các API này. Mã không đổi được cấu hình và không gọi được `/admin/*`. Không có màn hình tạo hay nhập mã.
- Dùng đăng nhập JWT hiện có, không thêm lớp chặn riêng. Đổi khóa JWT mặc định là bước triển khai ở mục 8.

### frontend

Trang mới và dịch vụ gọi API; bỏ trang cũ khỏi menu. HTML xem trước đặt trong iframe sandbox không cho chạy script. Không hiện số căn cước thành cột riêng.

### query-service

Chỉ hai thay đổi ở mục 5: số phiên khi khởi động và dòng log câu hỏi.

### desktop-app

- `CleanupPathPolicy.cs`: quy tắc đường dẫn, không phụ thuộc giao diện để kiểm thử được.
- `CleanupAgent.cs`: hỏi server mỗi 30 giây, nhận lượt, xóa, gửi kết quả. Chạy nền, không treo giao diện, không hiện thông báo. Dùng mutex để hai cửa sổ app không cùng xóa.
- Cấu hình thêm `AdminApiUrl` tùy chọn, chỉ nhận loopback. Không có giá trị thì tính năng tắt và app chạy như cũ.
- Mã kết nối ở tệp riêng `cleanup-agent.json` cạnh EXE, người triển khai đặt sẵn. Tệp không đóng gói, không commit và không bị ghi đè khi cập nhật.
- Kết quả ghi vào sổ tạm trên đĩa ngay sau từng tệp, gửi lại đến khi server nhận, rồi xóa khỏi sổ tạm. Mã dòng duy nhất để gửi lại không bị trùng.
- Không kết nối được server thì không xóa theo cấu hình cũ. Đợi kết nối lại.
- Chế độ `--qa` tắt tính năng, trừ khi có tham số QA riêng trỏ tới thư mục dữ liệu QA.

## 7. Nghiệm thu

Làm và thử local, chỉ dùng thư mục, MinIO và Postgres thử.

1. Trang mở được từ menu. Với 45 form giả: tìm, sắp xếp, sang trang, chọn nhiều, xem và xóa đúng dòng.
2. Xóa form xong không còn trong kho; `forms/` và `documents/` giữ nguyên số tệp.
3. Đặt giờ gần nhất: tự xóa đúng một lần, không hộp hỏi, nhật ký đủ tên tệp. Khởi động lại dịch vụ không chạy trùng.
4. Đường dẫn bị chặn báo đỏ; đường dẫn hợp lệ báo vàng và hiện số tệp.
5. Thư mục thử có tệp thường, đang mở, mới tạo, chỉ đọc, thư mục con, junction trỏ ra ngoài: chỉ tệp được phép bị xóa, tệp ngoài junction còn nguyên, mỗi trường hợp có dòng nhật ký.
6. Tắt app qua giờ hẹn, mở lại: xóa bù đúng một lần. Ngắt mạng lúc gửi kết quả: nhật ký sau đó vẫn đủ, không trùng.
7. Trong lúc app xóa, màn hình người dân không hiện gì; bốn tab và tải Word vẫn dùng được.
8. Xóa lịch sử chat: phiên và câu hỏi cũ đều hết; phiên đang dùng còn nguyên; Tổng quan vẫn mở khi không còn dữ liệu; khởi động lại `query-service` không cấp lại số phiên cũ.
9. Mã kết nối sai hoặc trống: app không nhận được lượt chạy và không gửi được nhật ký.
10. Test tự động cho quy tắc đường dẫn, lịch, chống chạy trùng và giới hạn `user_forms/`.

## 8. Thứ tự làm

1. **Đợt 1:** admin-service, query-service, frontend. Khối 2 thử bằng app giả lập.
2. **Đợt 2:** app C#.
3. **Server, chỉ sau khi người dùng duyệt riêng:** đối chiếu `main.py` của admin trên server; kiểm tra versioning của bucket; sao lưu; kiểm tra `ADMIN_USERNAME`, `ADMIN_PASSWORD` đã có giá trị, thiếu thì admin không khởi động; đặt `JWT_SECRET_KEY` và `CLEANUP_AGENT_KEY` ngẫu nhiên (không in, không commit; admin phải đăng nhập lại); thêm admin vào nhóm build từ source; cập nhật app và đặt cùng mã kết nối; thử quyền xóa với thư mục thử trước khi đặt thư mục máy quét. Mọi lịch tắt sẵn.

Quay lại: tắt lịch, trả image và gói app cũ. Bảng mới để lại không ảnh hưởng bản cũ. Tệp đã xóa không khôi phục được.

## 9. Chốt sau kiểm tra nền (30/11/2026)

Kiểm tra nền chạy admin hiện có bằng dữ liệu giả. Các điểm dưới đây bổ sung và được ưu tiên hơn nếu khác các mục trên.

- **Liệt kê form:** gọi storage với tiền tố đúng `user_forms/` (có `/` cuối). Không dùng lại API `/admin/user-forms`: nó bỏ tệp không phải `.docx`, biến lỗi storage thành danh sách rỗng, và tải tệp trả 500. Storage lỗi thì API mới trả 502 và giao diện báo lỗi. Cột ngày lấy từ `last_modified`. Tệp không theo dạng `user_forms/{phiên}/{tệp}` vẫn hiện, cột phiên để "—".
- **Xem form:** dùng `form-service /render` với đường dẫn MinIO. Chỉ nhận `.docx` trong `user_forms/`, tối đa 10 MB. Không đọc được thì báo "Không xem trước được", vẫn xóa được.
- **Ghi nhật ký trước khi xóa:** ghi dòng trạng thái "đang xóa" và commit, xóa tệp, rồi cập nhật kết quả. Khi khởi động lại, đối chiếu các dòng còn "đang xóa": tệp đã mất thì ghi đã xóa, tệp còn thì ghi lỗi để lượt sau xử lý. App C# làm tương tự với sổ tạm.
- **Giờ:** cột thời gian mới dùng `timestamptz`; API trả ISO có offset; giao diện hiện giờ Việt Nam.
- **Số phiên:** đánh dấu theo phần ngày nằm trong mã phiên, không quy đổi múi giờ. Admin ghi số lớn nhất trong cùng giao dịch với lệnh xóa. Query khi khởi động lấy số lớn nhất từ `query_logs`, `query_sessions` và bảng đánh dấu; bảng chưa có thì bỏ qua. Giữ cách cấp số hiện tại.
- **Phiên đang dùng:** khóa dòng và kiểm tra lại `last_accessed` trong chính giao dịch xóa, dùng giờ của Postgres; dòng đang bị khóa thì bỏ qua tới lượt sau.
- **Log câu hỏi:** bỏ nội dung câu hỏi và câu trả lời ở mọi dòng log của query, gồm nhánh hỏi tiếp và xác nhận.
- **Phiên bản bảng:** có bảng lưu số phiên bản cấu trúc, bắt đầu từ 1.
- **Đăng nhập:** `JWT_SECRET_KEY`, `ADMIN_USERNAME`, `ADMIN_PASSWORD` trống hoặc thiếu thì **chỉ admin** không khởi động và log nêu tên biến. Trong Compose dùng `${BIEN:-}`, không dùng `${BIEN:?}`, vì `:?` làm mọi lệnh Compose của cả hệ thống thất bại khi thiếu biến.

Lỗi có sẵn, ngoài phạm vi trừ khi người dùng yêu cầu: xóa PDF hoặc mẫu Word gốc để sót tệp trong MinIO (admin gọi `/files`, storage chỉ có `/delete`); trang `/admin/documents` không mở chi tiết; giờ ở "Truy vấn gần đây" lệch 7 tiếng; đăng nhập sai không hiện thông báo; lint đỏ 5 lỗi.

## 10. Chốt sau khi review phần web (01/12/2026)

- **Khởi động lại máy:** Docker không giữ thứ tự khởi động. Bộ lịch thử lại đến khi Postgres sẵn sàng. Lượt form theo lịch không liệt kê được kho thì giữ lại, ghi một dòng báo chờ và thử tiếp. Xóa tay gặp lỗi kho thì báo lỗi ngay, không tự thử lại.
- **Thư mục ngoài không bị kẹt lượt:** tệp bên trong thư mục được mang mọi tên Windows hợp lệ. Lượt đang chạy chuyển thành gián đoạn khi agent giữ lượt im lặng quá 10 phút và agent khác hỏi, hoặc khi chính agent đó báo phiên bản cấu hình mới. Kết quả gửi muộn của lượt gián đoạn vẫn được nhận vào nhật ký.
- **Chặn thêm:** thư mục OneDrive gốc, Desktop/Documents/Pictures... nằm ngay dưới OneDrive, `Windows.old`, `$Recycle.Bin`, `System Volume Information`, `Recovery`, `.docker`. Thư mục con sâu hơn trong OneDrive vẫn lưu được kèm cảnh báo.
- **Đã sửa lỗi có sẵn:** xóa văn bản thì xóa PDF, xóa mẫu Word thì xóa tệp mẫu, trừ khi còn hàng khác dùng chung tệp.
- **Giới hạn còn lại:** xóa văn bản có mẫu Word đi kèm, xóa cả bộ thủ tục, hoặc thay PDF bằng tệp khác tên vẫn để sót tệp trong MinIO.
- **Nhật ký xếp theo lượt:** lượt chưa xong đứng đầu, rồi theo giờ kết thúc mới nhất. Trong một lượt, dòng tổng kết trên cùng; kết quả gửi muộn nằm dưới dòng Gián đoạn của lượt đó, nên cột giờ có thể không giảm đều. Chỉ dòng tổng kết hiện số đếm. Lượt thư mục ngoài không có tệp thì hiện "Không có tệp để xóa."
- **Đăng nhập khi chạy local:** `docker-compose.yml` ở gốc cũng truyền ba biến đăng nhập. Phải đặt chúng trong `.env` ở gốc thì admin mới khởi động.

## 11. Chốt cho app C# (01/12/2026, người dùng đã duyệt)

Ưu tiên hơn nếu khác các mục trên. Vẫn chạy trong app như mục 3.

- **Cách xóa (thay `File.Delete` ở mục 5):** mở khóa tệp, kiểm tra vị trí thật, tuổi và liên kết, rồi xóa qua chính lần mở đó. Không qua Thùng rác. Tên kết thúc bằng dấu chấm hoặc dấu cách không được làm xóa nhầm tệp khác.
- **Dừng giữa lượt:** khi đang xóa, hỏi server mỗi 5 giây. Cấu hình đổi hoặc mất kết nối thì dừng. Phần đã làm vẫn gửi nhật ký.
- **Đường dẫn:** dùng vị trí thật của Desktop, Documents, Downloads, Pictures, Videos, Music, kể cả khi đã dời sang ổ khác. Chỉ nhận ổ cố định, không nhận USB. Khi bật xóa thư mục con, từ chối nếu bên trong có `.git`, `.ssh` hoặc `.docker`.
- **OneDrive:** tệp chỉ có trên cloud là tệp thường, không bị bỏ qua như symlink.
- **Nhật ký:** đường dẫn quá 1024 ký tự thì bỏ qua và ghi lý do với đường dẫn cắt ngắn, không xóa. Server từ chối hẳn kết quả (404, 409, 422) thì cất sổ tạm sang tệp riêng, không bỏ. Đường dẫn gửi đi luôn ghép từ thư mục server giao, không từ đường dẫn thật.
- **Cấu hình và mã:** `AdminApiUrl` hoặc `cleanup-agent.json` sai thì chỉ tắt tính năng. Không gửi mã qua proxy hoặc chuyển hướng. `cleanup-agent.json` nằm trong `.gitignore` và bị loại khỏi gói.
- **Server:** `contains_file` so thư mục đúng cả khi tên có ký tự đổi độ dài lúc so hoa thường, ví dụ `ß`.
- **Ngắt lượt cũ khi thư mục mới không dùng được:** báo cáo `invalid` đúng phiên bản hiện tại cũng ngắt lượt cũ theo mục 10. Server chỉ giao lượt mới sau báo cáo `valid`. Poll không kèm báo cáo không ngắt lượt nào.
