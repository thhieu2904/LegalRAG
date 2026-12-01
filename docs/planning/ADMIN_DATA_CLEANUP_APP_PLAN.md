# Kế hoạch app C# dọn thư mục ngoài (Đợt 2)

> Người thực hiện: Codex. Làm lần lượt từng phần, đánh dấu `- [x]` trong báo cáo khi test đạt. Không tạo nhánh, commit hay worktree. Claude review báo cáo và `git diff`.

**Mục tiêu:** app Windows chạy nền, nhận lượt từ admin, xóa hẳn tệp trong thư mục đã chọn và gửi nhật ký đầy đủ. Người dân không thấy gì.

**Kiến trúc:** một luồng nền trong app hỏi `admin-service` qua loopback. Bốn lớp tách rời: quy tắc đường dẫn, thao tác tệp Win32, sổ tạm, vòng lặp agent. Không thêm gói NuGet.

**Nền:** C# .NET 10, SDK 10.0.302, WinForms, P/Invoke kernel32/shell32.

**Thiết kế:** [ADMIN_DATA_CLEANUP_DESIGN.md](ADMIN_DATA_CLEANUP_DESIGN.md). Mục 11, rồi 10 và 9, ưu tiên hơn các mục trước. Hợp đồng API: `admin-service/src/routers/cleanup.py`, `admin-service/src/cleanup/database.py`. Mẫu hành vi: `scripts/dev/cleanup-qa/cleanup_agent_sim.py`.

## Ràng buộc chung

- Chỉ sửa trong `desktop-app/`. Không sửa `admin-service`, `frontend`, `query-service`, Compose, `docs/planning/`, hay phần WebView hiện có ngoài chỗ nêu dưới đây. Thấy server sai thì dừng và báo.
- Giữ `IsWebMessageEnabled=false`, `AreHostObjectsAllowed=false`. Không hộp thoại, thông báo hay thay đổi giao diện.
- Chỉ xóa tệp. Không xóa thư mục. Chỉ dùng thư mục và dữ liệu giả; không kết nối server thật, không đọc `docs/operations.local/`.
- Test chạy bằng `scripts/dev/cleanup-qa/qa.ps1 -Action test-policy` (dùng `Tests/PolicyTests.csproj`, kiểu `Check(...)`). Viết test trước, chạy thấy fail, rồi mới viết code. Test cũ vẫn phải đạt. Giữ `net10.0` cho dự án test và liên kết tệp nguồn mới vào đó.
- Không in hoặc ghi mã kết nối vào log, báo cáo, ảnh.

## Các tệp

| Tệp | Việc |
|---|---|
| `CleanupPathPolicy.cs` (mới) | Quy tắc đường dẫn, không đụng ổ đĩa |
| `CleanupFiles.cs` (mới) | Đường dẫn thật, duyệt tệp, xóa qua handle |
| `CleanupLedger.cs` (mới) | Sổ tạm JSONL trên đĩa |
| `CleanupAgent.cs` (mới) | HTTP, vòng lặp, luồng nền, mutex |
| `AppConfig.cs`, `Program.cs`, `MainForm.cs` | Cấu hình, tham số QA, bật/tắt agent |
| `.gitignore`, `scripts/Package.ps1`, `appsettings.server.json`, `README.md`, `QA.md` | Đóng gói và tài liệu |
| `Tests/` | Thêm tệp test theo từng lớp, gọi từ `Tests/Program.cs` |

## Các tình huống dễ gây hại, phải có test

1. Ổ đĩa hoặc thư mục biến mất lúc đối chiếu dòng "đang xóa": không được ghi là đã xóa (phần 3).
2. Server từ chối một dòng nhật ký: không lặp lại lượt đó mãi và không báo "không có tệp" (phần 4).
3. Tên tệp có ký tự thay thế UTF-16 lẻ: bỏ qua, không xóa (phần 2).
4. Máy ngủ giữa lượt, app khác đã nhận lượt: thức dậy phải dừng trước khi xóa tệp tiếp (phần 4).
5. Sổ tạm không ghi được (đĩa đầy): không xóa thêm tệp nào (phần 3, 4).

## Phần 1. Quy tắc đường dẫn

**Cung cấp:**

```csharp
internal sealed record ProtectedPaths(IReadOnlyList<string> Trees, IReadOnlyList<string> Exact);
internal static class CleanupPathPolicy {
    // null nếu được phép, ngược lại là lý do tiếng Việt
    public static string? Check(string directory, ProtectedPaths machine);
    public static bool IsInside(string root, string path); // theo ranh giới thư mục, không phân biệt hoa thường
    public static bool IsForbiddenChild(string name);      // .git, .ssh, .docker
}
```

- `Check` giữ đủ mọi quy tắc của `windows_directory` ở `admin-service/src/cleanup/policy.py`, cộng thêm: chặn khi bằng, nằm trong hoặc là cha của một mục `Trees`; chặn khi bằng hoặc là cha của một mục `Exact`.

- [ ] Test: mọi ca bị chặn và được phép trong `test_windows_directory_policy` (`admin-service/tests/test_cleanup.py`) cho cùng kết quả ở C#. Thêm các ca "Chặn thêm" ở mục 10 của thiết kế.
- [ ] Test với `Trees=[D:\Apps\Hcc]`, `Exact=[E:\MyDesktop]`: chặn `D:\Apps`, `D:\apps\hcc`, `D:\Apps\Hcc\x`, `E:\MyDesktop`; cho phép `D:\Apps\Hcc2`, `E:\MyDesktop\Scans`, `D:\MayQuet`.
- [ ] Viết code, test đạt.

## Phần 2. Thao tác tệp

**Cung cấp:**

```csharp
internal enum EntryKind { File, Link, Special, UnreadableDirectory }
internal sealed record FoundEntry(string Relative, EntryKind Kind);
internal sealed record DeleteOutcome(string Status, string? Reason); // deleted | skipped | error
internal sealed class CleanupRoot : IDisposable { // giữ handle thư mục gốc, không chia sẻ DELETE, nên không đổi tên được giữa lượt
    public static CleanupRoot Open(string directory, ProtectedPaths machine); // CleanupPathException(lý do) nếu không dùng được
    public IEnumerable<FoundEntry> Enumerate(bool includeSubdirectories);
    public (int Count, string? InvalidReason) Validate(bool includeSubdirectories); // Count chỉ đếm EntryKind.File
    public DeleteOutcome Delete(string relative, DateTimeOffset now);
    public bool? Exists(string relative); // null khi không chắc
}
internal static class CleanupMachine { public static ProtectedPaths Read(); }
```

- `CleanupMachine.Read`: `Trees` gồm Windows, Program Files (cả x86), ProgramData, AppData của người dùng, `AppContext.BaseDirectory`, `.ssh` và `.docker` trong hồ sơ. `Exact` gồm thư mục Users, hồ sơ, và vị trí thật của Desktop, Documents, Downloads (`SHGetKnownFolderPath`), Pictures, Videos, Music, gốc OneDrive (biến `OneDrive`, `OneDriveCommercial`, `OneDriveConsumer`).
- `Open`: ổ phải là `DriveType.Fixed`; chạy `Check` trên đường dẫn server giao **và** trên đường dẫn thật (`GetFinalPathNameByHandle`). Đường dẫn thật là UNC thì chặn.
- Duyệt và mở tệp bằng tiền tố `\\?\`. Thẻ reparse có bit name-surrogate (`0x20000000`) là `Link`; thẻ cloud (`(tag & 0xFFFF0FFF) == 0x9000001A`) là tệp hoặc thư mục thường; thẻ khác là `Special`. Không đi vào `Link`, `Special`. `desktop.ini`, `Thumbs.db` vẫn được liệt kê để có dòng bỏ qua.
- `Delete`: `CreateFileW` với quyền `DELETE | FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES`, share 0, `FILE_FLAG_OPEN_REPARSE_POINT`. Lỗi 32/33 là bỏ qua "Tệp đang mở.". Trên chính handle: kiểm tra loại, thẻ reparse, tuổi theo giờ tạo hoặc giờ sửa, lấy giờ mới hơn (dưới 10 phút hoặc ở tương lai thì bỏ qua), và đường dẫn thật phải đúng bằng gốc thật + `relative`. Xóa bằng `FileDispositionInfoEx` (DELETE, POSIX, IGNORE_READONLY); hệ tệp không hỗ trợ thì bỏ chỉ đọc rồi `FileDispositionInfo`, xóa lỗi thì trả lại thuộc tính.
- Tên có surrogate lẻ: bỏ qua với lý do, không xóa.
- Lỗi đọc một thư mục con: một dòng `UnreadableDirectory`, duyệt tiếp phần còn lại.
- Khi xóa, `Link` và `Special` thành dòng `skipped`, `UnreadableDirectory` thành dòng `error`; mỗi dòng có lý do.

- [ ] Test trên thư mục tạm thật, từng ca một kết quả. Xóa được: tệp thường, chỉ đọc, tên `a.` cạnh tên `a` (xóa `a.` thì `a` còn), đường dẫn dài hơn 260. Bỏ qua đúng lý do: tệp đang mở (kể cả mở với mọi quyền chia sẻ), mới tạo, giờ tương lai, `desktop.ini`, `Thumbs.db`, junction thư mục, tên có surrogate lẻ. Thư mục con rỗng và tệp sau junction còn nguyên.
- [ ] Test thay thư mục con bằng junction sau khi liệt kê, trước khi xóa: tệp bên ngoài còn nguyên, kết quả `skipped` hoặc `error`.
- [ ] Test `.git` trong thư mục con: không bật thư mục con thì hợp lệ, bật thì `InvalidReason` khác null.
- [ ] Test phân loại thẻ: `0xA000000C` và `0xA0000003` là link, `0x9000001A` và `0x9000601A` là thường, `0x80000023` là đặc biệt.
- [ ] Symlink tệp cần quyền: nếu máy không cho tạo thì in `NOT RUN`, không tính là đạt.
- [ ] Viết code, test đạt.

## Phần 3. Sổ tạm

**Cung cấp:**

```csharp
internal sealed record AssignedRun(string Id, int Version, string Directory, bool IncludeSubdirectories);
internal sealed record LedgerEntry(Guid Id, string Path, string Relative, string Status, string? Reason, bool Sent);
internal sealed class CleanupLedger { // mỗi thư mục trạng thái nhiều nhất một sổ đang mở
    public static Guid AgentId(string stateDirectory); // tạo một lần, giữ qua các lần mở app
    public static CleanupLedger? Load(string stateDirectory);
    public static CleanupLedger Create(string stateDirectory, AssignedRun run);
    public AssignedRun Run { get; }
    public bool LocalFinished { get; }
    public IReadOnlyList<LedgerEntry> Entries { get; }
    public Guid Begin(string relative);                       // ghi "deleting" xuống đĩa rồi mới trả về
    public void Finish(Guid id, string status, string? reason);
    public void MarkSent(IEnumerable<Guid> ids);
    public void MarkLocalFinished();
    public void Reconcile(Func<string, bool?> exists);
    public void Close();                                      // xóa sổ sau khi server nhận hết
    public string Quarantine(IEnumerable<LedgerEntry> rejected); // rejected-{run}-{giờ}.jsonl, giữ lại
}
```

- JSONL chỉ ghi thêm, `Flush(true)` sau mỗi dòng. Dòng cuối dở dang thì bỏ. `Path` ghép từ `Run.Directory` + `\` + `relative`; quá 1024 ký tự thì agent ghi `skipped` và không xóa, `Path` cắt còn 1024. `Reason` cắt còn 500. Dòng đã gửi vẫn được giữ đến khi `Close` để mở lại app không làm lại.
- Dòng `deleting` không bao giờ được gửi lên server.
- `Reconcile`: `true` → `error` "App dừng trước khi xác nhận xóa. Tệp vẫn còn."; `false` → `deleted` "Đã đối chiếu khi mở lại app."; `null` → `error` "App dừng trước khi xác nhận xóa. Không kiểm tra được tệp."

- [ ] Test: mở lại giữ đúng mã agent, mã dòng, trạng thái; dòng cuối bị cắt; ba nhánh `Reconcile`, trong đó gốc không mở được là `null`; gửi lại giữ nguyên nội dung từng mã; tệp sổ bị khóa thì `Begin` ném lỗi.
- [ ] Viết code, test đạt.

## Phần 4. Agent

**Cung cấp:**

```csharp
internal sealed record CleanupOptions(Uri Api, string Key, string StateDirectory, string? RequiredParent);
internal sealed class CleanupAgent : IDisposable {
    public CleanupAgent(CleanupOptions options, HttpMessageHandler? handler = null,
        TimeProvider? time = null, ProtectedPaths? machine = null);
    public void Start();                          // luồng nền IsBackground
    public void Stop();                           // dừng giữa hai tệp, chờ tối đa 2 giây
    internal void Step(CancellationToken cancel); // một vòng, để test gọi thẳng
}
```

- HTTP: `UseProxy=false`, `AllowAutoRedirect=false`, timeout 8 giây, header `X-Cleanup-Agent-Key`. Chỉ 2xx là thành công.
- Một `Step`:
  1. Có sổ thì đối chiếu rồi gửi các dòng chưa gửi theo lô tối đa 200. Lượt đã `LocalFinished` thì lô cuối `complete=true`, nhận xong thì `Close`.
  2. Poll không kèm kiểm tra để lấy cấu hình.
  3. Không có thư mục thì thôi. Có thì kiểm tra lại thật, đếm tệp, poll kèm `validation`.
  4. Có lượt thì tạo sổ, hoặc làm tiếp sổ cùng mã lượt và bỏ qua `relative` đã có. Server đã nhận hết các dòng của sổ nhưng không trả lại đúng lượt đó thì `Close`.
  5. Xóa từng tệp, `MarkLocalFinished`, gửi kết quả.
- `RequiredParent` (chỉ QA): thư mục server giao phải nằm trong đó hoặc chính là nó, không thì báo `invalid`.
- Đang xóa: trước tệp tiếp theo, nếu quá 5 giây từ lần hỏi cuối thì poll kèm `validation` đã tính. Lỗi mạng, khác phiên bản, hoặc không trả về đúng mã lượt thì dừng ngay. Phần đã làm được gửi với `complete=false`, sau đó mới báo phiên bản mới.
- Gửi kết quả: lỗi mạng, 401, 429, 5xx thì giữ sổ và thử lại ở vòng sau, chưa nhận lượt mới. 404 thì cất cả sổ. 409/422 thì gửi lô đó từng dòng một, dòng bị từ chối thì cất; sau đó gửi một dòng `error`, đường dẫn `{thư mục}\_ket-qua-bi-tu-choi`, lý do "Có N kết quả bị server từ chối, đang giữ trên máy.", rồi kết thúc lượt bình thường. Chính dòng này bị từ chối thì cất cả sổ.
- Nhịp 30 giây. Mutex `Global\HccLongPhu.Cleanup` (QA thêm hậu tố băm của thư mục trạng thái) giữ trên chính luồng nền; không lấy được hoặc không có quyền thì thử lại sau 30 giây; mutex bị bỏ rơi coi như lấy được. Lỗi bất ngờ trong một vòng không làm chết luồng hay app.

- [ ] Test bằng `HttpMessageHandler` giả mô phỏng `poll_agent`/`agent_results`, mỗi ý một test:
  - chạy một lượt đủ; lượt rỗng vẫn gửi `complete`; 450 dòng chia 200/200/50;
  - mất phản hồi `complete` thì gửi lại không trùng; tắt giữa lượt rồi mở lại làm tiếp, không ghi trùng;
  - đổi phiên bản giữa lượt thì tệp sau đó còn nguyên; mất mạng giữa lượt thì dừng; thức dậy thấy lượt khác thì dừng;
  - 401 không xóa gì; chuyển hướng 302 không gửi mã tới đích; 404, 409, 422 như trên và không lặp;
  - không ghi được sổ thì không xóa; mất kết nối thì không xóa theo cấu hình cũ.
- [ ] Viết code, test đạt.

## Phần 5. Gắn vào app và đóng gói

- `AppConfig` thêm tham số cuối `string? AdminApiUrl = null` và thuộc tính `Uri? CleanupApi`: http/https, loopback, không userinfo, đường dẫn `/`, không query; sai hoặc thiếu thì `null`, không ném lỗi.
- `cleanup-agent.json` cạnh EXE: `{"Key":"..."}`, ASCII in được, 1–512 ký tự. Sai hoặc thiếu thì tắt tính năng.
- Thư mục trạng thái: `%LOCALAPPDATA%\HccLongPhu\Cleanup`.
- `--qa` tắt tính năng, trừ khi có `--qa-cleanup <thư mục>`: đọc `cleanup-agent.json` trong đó, trạng thái ở `state`, `RequiredParent` là `files`. `--qa-cleanup` không kèm `--qa` là tham số sai.
- `MainForm`: `Start` sau `Shown`, `Stop` khi đóng. Không thêm giao diện.
- `appsettings.server.json` thêm `"AdminApiUrl": "http://localhost:8001"`. Hai tệp kia giữ nguyên.
- `.gitignore` thêm `cleanup-agent.json`; `Package.ps1` loại tệp này ở mọi cấp.

- [ ] Test: `AdminApiUrl` thiếu, rỗng, `https://example.org`, `http://192.168.1.1:8001`, `http://a@localhost`, rác → `null`; `http://localhost:8001`, `http://127.0.0.1:8001/`, `http://[::1]:8001` → nhận. Cấu hình cũ năm mục vẫn đọc được. Tệp mã: thiếu, JSON hỏng, rỗng, 513 ký tự, có dấu → tắt; 1 và 512 ký tự → bật. Tham số QA: ba tổ hợp nêu trên.
- [ ] Viết code, test đạt. Chạy `Build.ps1 -Publish` (0 cảnh báo, 0 lỗi) và `Package.ps1`. Trước khi đóng gói, đặt `cleanup-agent.json` giả vào thư mục publish: gói và SHA256SUMS không được có tệp này.
- [ ] Cập nhật `README.md`, `QA.md`.

## Phần 6. Thử app thật

Dùng stack `scripts/dev/cleanup-qa/qa.ps1 -Action up` và `-Action frontend`; app publish mở bằng `--qa --data-dir ... --qa-cleanup ...` với cấu hình riêng trỏ `http://localhost:19001`. Thư mục giả nằm trong `desktop-app/artifacts/qa/cleanup/files`. Mỗi ý cần ảnh hoặc dữ liệu, ghi PASS/FAIL/NOT RUN. **Tiêu chí là điều nhìn thấy trên màn hình:**

1. Trang Dọn dữ liệu: dán đường dẫn bị chặn thì báo đỏ; đường dẫn hợp lệ thì báo vàng, "Đang chờ app kiểm tra", rồi "Hợp lệ, có N tệp" đúng N và "App đang kết nối".
2. Đường dẫn server cho qua nhưng app phải chặn (không có thật, thư mục con có `.git` khi bật thư mục con): hiện "Không dùng được: lý do".
3. **Xóa ngay** với tệp thường, đang mở, mới tạo, chỉ đọc, thư mục con, `desktop.ini`, junction ra ngoài: chỉ tệp được phép mất; tệp sau junction còn; nhật ký có đủ từng tệp, lý do và dòng tổng kết.
4. Đặt giờ gần nhất: tự xóa đúng một lần. Tắt app qua hai mốc giờ rồi mở lại: xóa bù một lần, mốc cũ hiện đã gộp.
5. Kết thúc tiến trình app giữa lượt, và dừng container admin lúc gửi kết quả: mở lại thì nhật ký đủ, không trùng. Dừng admin giữa lúc đang xóa: sau 13 giây (5 giây nhịp + 8 giây timeout) không tệp nào mất thêm.
6. Tắt lịch hoặc đổi thư mục giữa lượt với ít nhất 5000 tệp: dừng, tệp còn lại nguyên vẹn, lượt hiện Gián đoạn. Nếu 5000 tệp xóa xong trước khi kịp đổi thì tăng số tệp.
7. Trong lúc xóa: bốn tab, cuộn, đổi cỡ cửa sổ và tải Word vẫn dùng được; không có cửa sổ hay thông báo mới. Phần không có backend thì ghi NOT RUN.
8. Mã sai và không có tệp mã: app mở bình thường, admin không hiện app kết nối, không tệp nào mất. Mở `--qa` không có `--qa-cleanup`: không có yêu cầu nào tới cổng 19001.
9. Mở hai cửa sổ app cùng thư mục QA (profile `--data-dir` khác nhau): mỗi tệp chỉ có một dòng nhật ký. Đóng cửa sổ đầu, cửa sổ còn lại nhận việc trong khoảng 30 giây.

Xong thì dừng stack bằng `-Action stop`. Báo cáo `desktop-app/artifacts/qa/cleanup/REPORT.md`: từng tiêu chí, ảnh hoặc dữ liệu, lệnh đã chạy, điều chưa chạy, điều làm khác kế hoạch và lý do.

## Bổ sung sau review lần 1 (01/12/2026)

Phần 1 và 3 đạt. Phần 2 đạt, gồm cả các ca junction do Claude chạy lại (119 kiểm tra); symlink tệp còn NOT RUN. Lỗi server ở phần 4 đã sửa. Phần còn lại ưu tiên hơn nội dung trên nếu khác:

1. `CleanupFiles.EnumerateInternal`: không đọc được **thư mục gốc** thì đang trả danh sách rỗng, nên lượt sẽ báo nhầm "Không có tệp để xóa". Phải ném `CleanupPathException`; agent không được `MarkLocalFinished` và thử lại ở vòng sau.
2. `Enumerate(true)` khi xóa phải tự kiểm tra lại `.git`, `.ssh`, `.docker`, vì chúng có thể xuất hiện sau `Validate`. Gặp thì ném `CleanupPathException`, chưa xóa tệp nào; vòng sau báo `invalid`.
3. `Delete`: giờ tệp ngoài khoảng `DateTime` không được ném lỗi; trả `skipped` "Thời gian tệp không hợp lệ.". Trong agent, lỗi bất ngờ khi xóa một tệp thành dòng `error` rồi sang tệp khác; chỉ lỗi ghi sổ mới dừng cả lượt.
4. Sổ tạm hỏng (`InvalidDataException`, JSON hoặc base64 sai): agent cất nguyên tệp thành `corrupt-{giờ}.jsonl` rồi chạy tiếp. Tệp `agent-id` hỏng: cất lại và tạo mã mới. Không được kẹt im lặng mãi. Lỗi khóa tệp thì chỉ thử lại.
5. Agent tra `relative` đã làm bằng một `HashSet` tạo một lần; không gọi `Ledger.Entries` trong vòng lặp từng tệp.
6. Fixture test tự dọn khi đạt, và gỡ junction trước khi dọn; chỉ giữ lại khi fail.
