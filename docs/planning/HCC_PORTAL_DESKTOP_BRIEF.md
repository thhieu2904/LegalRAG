# Nguồn Zalo OA và yêu cầu web HCC / app C#

Ngày tiếp nhận: 2026-10-07 (Asia/Saigon).

Tài liệu đầu vào cho dự án, không phải xác nhận pháp lý hoặc kết quả kiểm tra website nguồn. Khi làm tiếp, đọc tài liệu này và bản TXT trước; không yêu cầu người dùng gửi lại các link đã có.

## 1. Bản gốc và nguyên tắc sử dụng

- Bản TXT giữ nguyên: [zalo-oa-menu-20261007.txt](./inputs/zalo-oa-menu-20261007.txt).
- Menu nhanh bổ sung từ tin nhắn cùng ngày: [zalo-oa-quick-menu-20261007.txt](./inputs/zalo-oa-quick-menu-20261007.txt).
- Nguồn ban đầu: tệp Pasted text.txt do người dùng gửi trong chat, attachment f2c7ff4b-98eb-423b-87ee-3dbbefe017ba.
- Các nhãn “Hiện”, “Mở trang web”, “Chỉnh sửa” là nội dung màn hình OA được sao chép, không phải lệnh cần thực hiện.
- Giữ nguyên nhãn menu, URL, query parameters, ID thủ tục và số điện thoại trong bản nguồn. Không tự thay ID, thêm thủ tục, đổi hotline hoặc gọi các dịch vụ.
- Chưa xác minh hoạt động/đích chuyển hướng của các link trong lượt tiếp nhận này. Nếu cần chuẩn hóa URL hay tên thủ tục, kiểm tra riêng và giữ bản gốc.
- MD dùng để tra cứu và triển khai; TXT dùng để đối chiếu nguyên văn.

## 2. Phạm vi người dùng đã thống nhất

### Website công khai của Trung tâm HCC

- Hỗ trợ tốt PC và mobile.
- Phạm vi danh mục bám theo menu HCC người dùng cung cấp, gồm cả menu nhanh vừa bổ sung. **Không yêu cầu gửi thêm 9 thủ tục.**
- Nguồn tổng hợp có **40 mục hành động** thuộc 4 nhóm. Nếu lấy **20 thủ tục + 3 mục Cổng DVC + 6 menu nhanh**, có đúng **29 mục dịch vụ/thủ tục/tiện ích** (26 URL và 3 Chatbot), không phải 29 thủ tục độc lập.
- Nếu thêm nhóm **11 mục thông tin/liên hệ**, tổng là **40 mục** (34 URL, 3 số điện thoại, 3 Chatbot). Cần chốt hiển thị 29 mục chính và nhóm thông tin riêng, hay tất cả 40 mục trong cùng cổng.
- Có URL công khai trên Vercel hoặc nền tảng tương đương, dùng làm link từ Zalo OA.
- Dùng chính website “Tiện ích HCC” này cho tab “Văn bản thường gặp” của app C#, không duy trì hai danh mục khác nhau và không đổi tên tab theo tên website. Phạm vi website hiện tại đã thu gọn còn 20 thủ tục theo mục 10; các ghi chú 29/40 mục ở trên là phương án trước đó.
- Website danh mục công khai độc lập với LegalRAG local. Không trỏ AI/QR/API local bằng localhost cho người dùng công khai.
- Người dùng yêu cầu cộng thêm menu nhanh vào nguồn tổng hợp; khi lên bố cục web, giữ phân nhóm để phân biệt thủ tục và tiện ích. Chưa quyết định triển khai chức năng riêng trên web cho các mục chỉ kích hoạt Chatbot.
- Chưa có nội dung hướng dẫn chi tiết từng thủ tục; không tự viết nội dung pháp lý như đã được cơ quan duyệt.

### App Windows C#

- Cửa sổ co giãn, tự quản lý bốn tab ở đầu app.
- Theo yêu cầu ngày 2026-10-08, tên/thứ tự bốn tab giữ nguyên: **Văn bản thường gặp**, **Cổng Dịch vụ công**, **Chat AI**, **Tra cứu hồ sơ**. Đã đối chiếu với `frontend/src/constants/routes.constants.ts`; không sửa tên trong frontend.
- Người dùng đã chốt tên cửa sổ/shortcut **Trung tâm HCC Long Phú**, icon dùng logo HCC gốc. EXE chính nằm trong thư mục riêng cùng dependency/config; bản server đặt trên ổ D, mở bằng shortcut Desktop có icon, không autostart. Cửa sổ mở phóng to và vẫn co giãn/thu/phóng/đóng bình thường.
- **Ưu tiên P0 ngay từ bản đầu tiên:** giao diện app C# riêng, không nhái UI trình duyệt, không thanh địa chỉ/URL/domain thường trực hoặc header/navigation web bị lặp. Người dùng chỉ chọn chức năng, không cần biết địa chỉ bên trong. Khung bốn tab C# luôn giữ nguyên khi mở link thủ tục thông thường.
- URL nằm trong cấu hình điều hướng; trạng thái tải/lỗi/thử lại dùng tên chức năng dễ hiểu. Không biến việc ẩn URL thành giả mạo nguồn hoặc bỏ cảnh báo, xác thực và quyền truy cập. Chi tiết P0 được ghi trong `docs/operations.local/desktop-shell-20261007/PLAN.md`, mục 0.
- Định hướng C# + WebView2 (Edge/Chromium), không đồng nhất với Google Chrome.
- Mỗi tab giữ một WebView2 riêng; chuyển tab không tải lại trang đang nhập. Giữ nháp trong phiên không đồng nghĩa lưu qua đóng app/reload/crash.
- Tab Văn bản thường gặp: website HCC công khai.
- Tab Cổng Dịch vụ công: nguồn DVC chính thức.
- Tab Chat AI: frontend LegalRAG local, gồm luồng điền mẫu Word hiện có.
- Tab Tra cứu hồ sơ: nguồn tra cứu chính thức.
- Có thể dựng/test UI tại máy phát triển trước; chưa cần Tailscale hay đọc server.
- URL local chưa chạy thì hiện chưa kết nối, không giả vờ AI/QR/Word đã hoạt động.
- Dev có thể dùng frontend localhost:3006; triển khai hiện tại phục vụ frontend ở localhost:3000. Chat thật còn cần backend/API tương ứng.
- Docker/backend được giữ riêng; C# là client/shell, không phải viết lại thành C# hoặc monolith.
- Chưa tạo/cài app C#, chưa thay BAT/shortcut hoặc cập nhật server cho phương án này.
- Yêu cầu mới nhất, phạm vi local/server và prompt dành phiên triển khai riêng nằm tại `docs/planning/HCC_DESKTOP_APP_HANDOFF.md`; không hỏi lại các lựa chọn đã chốt.

## 3. Kiểm kê nguồn

| Nhóm OA | Tổng mục con | Link website | Gọi điện | Zalo Chatbot |
| --- | ---: | ---: | ---: | ---: |
| 🌍 CỔNG DỊCH VỤ CÔNG | 3 | 3 | 0 | 0 |
| THÔNG TIN HÀNH CHÍNH | 11 | 8 | 3 | 0 |
| THỦ TỤC NỘP HỒ SƠ | 20 | 20 | 0 | 0 |
| Menu nhanh | 6 | 3 | 0 | 3 |
| Tổng | 40 | 34 | 3 | 3 |

Sau bổ sung, có 40 mục menu/hành động, 34 URL, 3 số điện thoại, 3 hành động Chatbot. Riêng nhóm thủ tục vẫn có 20 mục. Cách ra số 29 là 20 thủ tục + 3 Cổng DVC + 6 menu nhanh, không tính 11 mục thông tin/liên hệ. Vì vậy không hỏi người dùng gửi thêm 9 thủ tục để đủ 29.

## 4. 🌍 CỔNG DỊCH VỤ CÔNG — 3 mục

| Nhãn nguồn OA | Hành động | Giá trị nguyên văn |
| --- | --- | --- |
| NỘP HỒ SƠ TRỰC TUYẾN | Mở trang web | https://dichvucong.gov.vn/dvc-dich-vu-cong-truc-tuyen |
| TRA CỨU HỒ SƠ ĐÃ NỘP | Mở trang web | https://dichvucong.gov.vn/tra-cuu-ho-so |
| 💲 TT TRỰC TUYẾN | Mở trang web | https://dichvucong.gov.vn/p/home/dvc-thanh-toan-truc-tuyen.html |

## 5. THÔNG TIN HÀNH CHÍNH — 11 mục

| Nhãn nguồn OA | Hành động | Giá trị nguyên văn |
| --- | --- | --- |
| 👀AI TRUNG TÂM PVHCC | Mở trang web | https://motcua-service.tayninh.gov.vn/tthcai/?typeInapp=1 |
| 🌎TRANG THÔNG TIN XÃ | Mở trang web | https://longphu.cantho.gov.vn/ |
| 📑 LỊCH LÀM VIỆC | Mở trang web | https://lichlamviec.cantho.gov.vn/work-schedule/detail?agency-id=68e6829315860c382b288d5c&tag-id=68ad5d1a12caf7536b7a6bef |
| CỔNG THÔNG TIN TPCT | Mở trang web | http://cantho.gov.vn/ |
| 🌏TRANG CÔNG AN TPCT | Mở trang web | https://congan.cantho.gov.vn/ |
| CỔNG BÁO CÁO ĐIỆN TỬ | Mở trang web | https://baocao.vanbanxalongphu.shop/ |
| 🌦 DỰ BÁO THỜI TIẾT | Mở trang web | https://thoitiet.online/can-tho/xa-long-phu/hang-gio/ |
| 🔍 TRA CỨU VĂN BẢN | Mở trang web | https://chinhphu.vn/he-thong-van-ban?typeInapp=1&zarsrc=1303&utm_source=zalo&utm_medium=zalo&utm_campaign=zalo |
| ☎ LIÊN HỆ TT PV HCC | Gọi điện | 02993856623 |
| 📞HOTLINE TTPVHCC XÃ | Gọi điện | 0919243015 |
| 📞HOTLINE CÔNG AN XÃ | Gọi điện | 0782952113 |

Link AI này thuộc domain Tây Ninh, không phải AI local của LegalRAG. Chưa quyết định đưa link này vào web public hoặc thay bằng dịch vụ khác.

## 6. THỦ TỤC NỘP HỒ SƠ — 20 mục

Giữ nguyên thứ tự và tên menu nguồn; chưa chuẩn hóa thành tên pháp lý đầy đủ.

| STT | Nhãn nguồn OA | URL nguyên văn |
| ---: | --- | --- |
| 1 | Chứng thực bản sao | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e22-77ef-819f-e49460350904&formalityCaseId=019d2e45-9f74-7708-b183-4a33c75cddf8 |
| 2 | Trích lục hộ tịch | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-867c-72db-b6a7-dcbd8c763807&formalityCaseId=019d62ec-f5f3-7429-afd0-1d8765b43722 |
| 3 | Thủ tục ĐK kết hôn | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-a15eb239a6fe&formalityCaseId=019d4346-42c5-71a1-9328-f59faac00421 |
| 4 | Xác nhận hôn nhân | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eb3-7019-bf3f-fc58c9ee44b9&formalityCaseId=019db0ca-2db5-749f-8967-9cd8d16b1b80 |
| 5 | Đăng ký khai sinh | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fe0-70ac-b9d6-5e9e20d6eef7&formalityCaseId=019dd20f-6f0d-72cd-9eca-fbc9d34053a6 |
| 6 | Đăng ký khai tử | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-3fac-7489-b53b-9c6c958f2da4&formalityCaseId=019d6642-b82d-75cb-b429-16055891d02c |
| 7 | Đăng ký kinh doanh | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d76d-737f-81b9-69258b07240b&formalityCaseId=019d2d41-c455-77e6-b794-851978dd6f26 |
| 8 | Chứng thực chữ ký | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e2e-7359-b42f-d5dc8d74741b&formalityCaseId=019e765b-3568-746a-baed-ccf7b0ed2ceb |
| 9 | Cải chính thông tin | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-671e-714b-8fd6-8230c82f7867&formalityCaseId=019d46b2-6869-701e-bdec-de093fe3ed41 |
| 10 | Làm lại khai sinh | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6eac-7598-b88b-15f8a61b366a&formalityCaseId=019db0c8-fec4-736c-bc7f-8c1c8200dd9b |
| 11 | Đính chính giấy đất | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-76cb-741b-996e-33d1ef50be50&formalityCaseId=019db442-12f1-725c-8fc2-925499bf4817 |
| 12 | Đăng ký lại kết hôn | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-6711-733d-b674-f82cb6606242&formalityCaseId=019db0b0-bfb7-708a-bb44-bba0f0ae7b4c |
| 13 | Kết hôn nước ngoài | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e13-728a-a0cd-635811d8432e&formalityCaseId=019db0ab-eb69-72ad-90e9-b06582975b20 |
| 14 | Chấm dứt kinh doanh | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfb-d748-72d1-848f-3607bc86e647&formalityCaseId=019d2d40-813b-75e0-b8e7-68c3707257c0 |
| 15 | Thay đổi kinh doanh | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfc-d9ca-768c-a8f4-cc0dff5f41ed&formalityCaseId=019d2d41-218b-75ca-a39f-8948df4f68a0 |
| 16 | Đăng ký đất đai | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-8678-770b-8917-1872078767cd&formalityCaseId=019db5d6-20e7-734e-931f-cef4ff956f81 |
| 17 | Chứng thực hợp đồng | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e59-72ab-ae1a-a2985865d253&formalityCaseId=019db071-5310-75d8-a000-cb908a01be02 |
| 18 | Chứng thực di sản | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-9daf-70da-8f48-223498332346&formalityCaseId=019e8cd2-ea69-723e-826c-ce7b795e5dda |
| 19 | Từ chối nhận di sản | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-95e6-7578-ba2d-d1b4373cd174&formalityCaseId=019db06d-9cb0-71c9-a933-c91345883110 |
| 20 | chuyển mục đích đất | https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfa-867b-703e-a311-18fc1df76fc8&formalityCaseId=019db5cc-268b-74fa-b56d-659369f3f901 |

## 7. Menu nhanh — 6 mục

| Nhãn nguồn OA | Hành động | Giá trị nguyên văn |
| --- | --- | --- |
| 🔢 BẤM SỐ TRỰC TUYẾN | Mở trang web | http://batso.vnptsoctrang.vn/motcualpu/go?check=_kiemtra |
| ☑ KẾT QUẢ BẤM SỐ TT | Mở trang web | http://batso.vnptsoctrang.vn/motcualpu/go?check=_ketqua |
| ⏰ ĐẶT LỊCH HẸN GIỜ | Kích hoạt Zalo Chatbot | Đặt lịch hẹn giờ (id: 5cf07aef46aaaff4f6bb) |
| 😀 ĐÁNH GIÁ PHỤC VỤ | Mở trang web | https://hcc-longphu-vote.vercel.app/ |
| 📩PHẢN ÁNH KIẾN NGHỊ | Kích hoạt Zalo Chatbot | Phản ánh kiến nghị (id: 943ada25e6600f3e5671) |
| 🔍 HỎI ĐÁP THỦ TỤC | Kích hoạt Zalo Chatbot | Hỏi đáp (id: edc9c8d6f4931dcd4482) |

- Tin nhắn kết thúc bằng “Ch”, chưa đủ thông tin để tính là một mục menu. Giữ trong bản TXT, không đếm thành mục thứ 7.
- Ba mục Chatbot chưa được cung cấp URL website. Các ID là định danh luồng được người dùng sao chép, không phải URL hoặc API key. Không tự biến chúng thành link, giả vờ mở được trong WebView2 hoặc thực thi Chatbot.
- Không tự mở URL bấm số/đặt lịch/đánh giá để kiểm tra vì có thể dẫn tới thao tác trên dịch vụ thật. Lượt này chỉ lưu nguồn và kiểm đếm.

## 8. Chỉ hỏi điểm chưa chốt khi làm tiếp

1. Website lấy 29 mục chính (20 thủ tục + 3 Cổng DVC + 6 menu nhanh), và hiển thị nhóm 11 thông tin/liên hệ riêng, hay gom tất cả 40 mục? Không hỏi lại nguồn các mục đã có.
2. Ba mục Chatbot trên website sẽ dẫn về Zalo OA, hay cần xây chức năng/form web riêng? Nếu chọn dẫn về OA, cần URL OA công khai do người dùng cung cấp.

Không hỏi lại tên/link/số điện thoại/ID đã có trong mục 4–7. Những lựa chọn mới của người dùng cần cập nhật vào tài liệu này.

## 9. Trạng thái

- Đã đọc và lưu nguồn; chưa thay dữ liệu thủ tục trong code.
- Bản TXT sao chép đúng từng byte (SHA-256 khớp, 6006 byte). Đã đối chiếu 34 nhãn/giá trị trong các bảng MD với nguồn: khớp 31 URL và 3 số điện thoại.
- Đã lưu menu nhanh bổ sung và cập nhật số lượng, phân loại và các điểm chưa chốt. Bản TXT nguồn đầu tiên vẫn giữ nguyên, không gộp/ghi đè.
- Đã đối chiếu nguồn tổng hợp: 40 nhãn/hành động/giá trị khớp; phân nhóm 29 mục chính và 11 thông tin/liên hệ được ghi rõ.
- Chưa tạo website public/app C# mới, commit, push, publish Vercel hoặc cập nhật server trong lượt này.
- Những thay đổi/tài liệu không liên quan hiện có trong workspace được giữ nguyên.

## 10. Phạm vi website đã thu gọn — 07/10/2026

- Người dùng sửa yêu cầu trong lượt triển khai: chỉ cần **20 thủ tục thường gặp** ở mục 6, cùng header tên **Trung tâm Phục vụ hành chính công xã Long Phú**, logo và màu nhận diện.
- Trang mới chỉ hiển thị 20 mục; không đưa 3 mục Cổng DVC, 6 menu nhanh hoặc 11 thông tin/liên hệ vào danh mục của trang này. Không cần URL Zalo OA cho phạm vi hiện tại.
- Giữ tìm kiếm tiếng Việt có/không dấu, lọc nhóm, responsive và chế độ `?desktop=1` để ẩn phần đầu trang lớn khi nhúng C#.
- Website tĩnh độc lập nằm tại `hcc-portal/`; danh mục nằm tại `hcc-portal/data/catalog.json`. Logo dùng bản gốc `frontend/public/LOGO_HCC.jpg`, màu chủ đạo đỏ–vàng.
- Các bảng và TXT nguồn đầy đủ bên trên được giữ nguyên để tham chiếu. Phạm vi mục 10 này thay thế lựa chọn 29/40 mục trong các ghi chú trước.

### Kết quả triển khai phạm vi mục 10

- Đã tạo website tĩnh độc lập `hcc-portal/`, với 20 tên/URL/thứ tự khớp mục 6, logo gốc và màu đỏ–vàng.
- Kiểm tra nguồn, build và `git diff --check`: PASS.
- Đã làm lại giao diện sau phản hồi về tính thẩm mỹ: header trắng với logo gốc, font Be Vietnam Pro lưu trong trang, bộ lọc ở bên trái trên PC, thẻ danh mục hai cột, tìm kiếm đặt trước bộ lọc trên điện thoại. Tên thủ tục 16 px và vùng bấm lớn.
- Trình duyệt local: tìm kiếm tiếng Việt có/không dấu, lọc nhóm, trạng thái rỗng và đặt lại hoạt động. 320/390 px một cột, 768/1024/1440 px hai cột; không tràn ngang. Chế độ `?desktop=1` giữ tìm kiếm và đủ 20 mục. Không ghi nhận lỗi console.
- Ảnh kiểm tra bản mới nằm tại `artifacts/hcc-portal-redesign-20261007/`; bản trước lưu tại `artifacts/hcc-portal-20261007/`. Hướng dẫn chạy và sửa danh mục nằm tại `hcc-portal/README.md`.
- Đã publish Vercel production theo yêu cầu tiếp theo: [tien-ich-hcc-long-phu.vercel.app](https://tien-ich-hcc-long-phu.vercel.app/). Deployment `dpl_BTK8mnbmUYjUY8fnSs62mEw8GvkQ` có trạng thái READY, target production.
- Kiểm tra production: 12 tệp public trả về HTTP 200 và khớp bản build theo từng byte; giao diện có đủ 20 mục, tìm kiếm/lọc và `?desktop=1` hoạt động. Bằng chứng nằm tại `artifacts/hcc-portal-production-20261007/`.
- Tích hợp app C# thật, kiểm tra điện thoại thật/Zalo/Safari và luồng trên từng nguồn DVC: **NOT RUN**. Chưa commit/push.

### Bàn giao URL cho shell C#

- Người dùng đã gửi lại hai URL production để dùng cho bước C# tiếp theo:
  - PC/mobile/Zalo OA: https://tien-ich-hcc-long-phu.vercel.app/
  - Tab Văn bản thường gặp của app: https://tien-ich-hcc-long-phu.vercel.app/?desktop=1
- Đã đối chiếu lại hai trang trực tiếp bằng trình duyệt: có đủ 20 link thủ tục; bản desktop ẩn phần đầu trang lớn, vẫn giữ tìm kiếm và bộ lọc. Các link thủ tục dùng `_blank`/`noopener noreferrer`; không ghi nhận lỗi console ở tab desktop trong lượt này.
- Chỉ kiểm tra trang và cập nhật tài liệu kết nối; chưa tạo app C#, commit/push hoặc sửa server trong lượt tiếp nhận URL. Kế hoạch tích hợp nằm tại `docs/operations.local/desktop-shell-20261007/PLAN.md`.
