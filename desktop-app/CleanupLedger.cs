using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HccLongPhu;

internal sealed record AssignedRun(string Id, int Version, string Directory, bool IncludeSubdirectories);
internal sealed record LedgerEntry(Guid Id, string Path, string Relative, string Status, string? Reason, bool Sent);

internal sealed class CleanupLedger
{
    private const string LedgerName = "active.jsonl";
    private static readonly JsonSerializerOptions JsonOptions = new()
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly string file;
    private readonly Dictionary<Guid, LedgerEntry> entries = [];
    private readonly HashSet<Guid> rejected = [];
    private readonly HashSet<Guid> summaries = [];
    private int reportedRejections;
    private bool unavailable;

    public AssignedRun Run { get; }
    public bool LocalFinished { get; private set; }
    public IReadOnlyList<LedgerEntry> Entries => entries.Values.ToArray();
    internal bool HasPendingSummary => rejected.Count > reportedRejections || summaries.Any(id => !entries[id].Sent);

    internal IEnumerable<LedgerEntry> Pending(bool summary) => entries.Values.Where(entry =>
        !entry.Sent && IsFinalStatus(entry.Status) && !rejected.Contains(entry.Id) && summaries.Contains(entry.Id) == summary);

    internal HashSet<string> ProcessedRelatives() =>
        new(entries.Values.Where(entry => !summaries.Contains(entry.Id)).Select(entry => entry.Relative), StringComparer.Ordinal);

    private CleanupLedger(string file, AssignedRun run)
    {
        this.file = file;
        Run = run;
    }

    public static Guid AgentId(string stateDirectory)
    {
        Directory.CreateDirectory(stateDirectory);
        string file = Path.Combine(stateDirectory, "agent-id");
        try { return ReadAgentId(file); }
        catch (FileNotFoundException) { }
        catch (InvalidDataException)
        {
            File.Move(file, Path.Combine(stateDirectory, $"corrupt-agent-id-{Timestamp()}"));
        }

        var id = Guid.NewGuid();
        try
        {
            WriteNew(file, Encoding.ASCII.GetBytes(id.ToString("D")));
            return id;
        }
        catch (IOException) when (File.Exists(file))
        {
            return ReadAgentId(file);
        }
    }

    private static Guid ReadAgentId(string file)
    {
        if (Guid.TryParseExact(File.ReadAllText(file), "D", out var id) && id != Guid.Empty)
            return id;
        throw new InvalidDataException("Mã định danh app trong sổ tạm không hợp lệ.");
    }

    public static CleanupLedger Create(string stateDirectory, AssignedRun run)
    {
        CheckRun(run);
        Directory.CreateDirectory(stateDirectory);
        string file = Path.Combine(stateDirectory, LedgerName);
        WriteNew(file, SerializeLine(new Record("run", Run: run)));
        return new CleanupLedger(file, run);
    }

    public static CleanupLedger? Load(string stateDirectory)
    {
        string file = Path.Combine(stateDirectory, LedgerName);
        try { return LoadFile(file); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception error) when (error is InvalidDataException or JsonException or FormatException)
        {
            File.Move(file, Path.Combine(stateDirectory, $"corrupt-{Timestamp()}.jsonl"));
            return null;
        }
    }

    private static CleanupLedger LoadFile(string file)
    {
        var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using (stream)
        {
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            int lastNewline = Array.LastIndexOf(bytes, (byte)'\n');
            int firstNewline = Array.IndexOf(bytes, (byte)'\n');
            if (firstNewline < 0 || ReadRecord(bytes.AsSpan(0, firstNewline)) is not { Type: "run", Run: { } run })
                throw new InvalidDataException("Sổ tạm thiếu thông tin lượt dọn.");
            CheckRun(run);
            var ledger = new CleanupLedger(file, run);
            int start = firstNewline + 1;
            while (start <= lastNewline)
            {
                int end = Array.IndexOf(bytes, (byte)'\n', start);
                ledger.Apply(ReadRecord(bytes.AsSpan(start, end - start)));
                start = end + 1;
            }
            if (lastNewline != bytes.Length - 1)
            {
                stream.SetLength(lastNewline + 1);
                stream.Flush(flushToDisk: true);
            }
            return ledger;
        }
    }

    public Guid Begin(string relative)
    {
        if (LocalFinished || relative.Length == 0)
            throw new InvalidOperationException("Không thể thêm tệp vào sổ tạm.");
        var id = Guid.NewGuid();
        string? rawRelative = EncodeInvalidUtf16(relative);
        var record = new Record("begin", Id: id, Relative: rawRelative is null ? relative : null, RawRelative: rawRelative);
        Append(record);
        return id;
    }

    public void Finish(Guid id, string status, string? reason)
    {
        if (!entries.TryGetValue(id, out var entry) || entry.Status != "deleting" || !IsFinalStatus(status))
            throw new InvalidOperationException("Không thể cập nhật kết quả dòng này trong sổ tạm.");
        Append(new("finish", Id: id, Status: status, Reason: reason is null ? null : Limit(reason, 500)));
    }

    public void MarkSent(IEnumerable<Guid> ids)
    {
        Guid[] sent = ids.Distinct().ToArray();
        if (sent.Any(id => !entries.TryGetValue(id, out var entry) || !IsFinalStatus(entry.Status)))
            throw new InvalidOperationException("Chỉ có thể đánh dấu đã gửi cho dòng có kết quả.");
        if (sent.Length > 0)
            Append(new("sent", Ids: sent));
    }

    public void MarkLocalFinished()
    {
        if (entries.Values.Any(entry => entry.Status == "deleting"))
            throw new InvalidOperationException("Sổ tạm vẫn có dòng đang xóa.");
        if (!LocalFinished)
            Append(new("local-finished"));
    }

    public void Reconcile(Func<string, bool?> exists)
    {
        foreach (var entry in entries.Values.Where(entry => entry.Status == "deleting").ToArray())
            switch (exists(entry.Relative))
            {
                case true:
                    Finish(entry.Id, "error", "App dừng trước khi xác nhận xóa. Tệp vẫn còn.");
                    break;
                case false:
                    Finish(entry.Id, "deleted", "Đã đối chiếu khi mở lại app.");
                    break;
                default:
                    Finish(entry.Id, "error", "App dừng trước khi xác nhận xóa. Không kiểm tra được tệp.");
                    break;
            }
    }

    public void Close()
    {
        CheckAvailable();
        File.Delete(file);
        unavailable = true;
    }

    public string Quarantine(IEnumerable<LedgerEntry> rejected)
    {
        CheckAvailable();
        string target = Path.Combine(Path.GetDirectoryName(file)!, $"rejected-{Run.Id}-{Timestamp()}.jsonl");
        WriteNew(target, stream =>
        {
            WriteLine(stream, new { Run, LocalFinished });
            foreach (var entry in rejected)
                WriteLine(stream, new { Entry = entry, RawRelative = EncodeInvalidUtf16(entry.Relative) });
        });
        return target;
    }

    internal void Reject(LedgerEntry entry)
    {
        Quarantine([entry]);
        Append(new("rejected", Id: entry.Id));
    }

    internal void RecordRejectionSummary()
    {
        if (rejected.Count > reportedRejections)
            Append(new("rejection-summary", Id: Guid.NewGuid(), RejectedCount: rejected.Count));
    }

    internal void QuarantineAll()
    {
        CheckAvailable();
        File.Move(file, Path.Combine(Path.GetDirectoryName(file)!, $"rejected-{Run.Id}-all-{Timestamp()}.jsonl"));
        unavailable = true;
    }

    internal static bool IsQuarantined(string stateDirectory, string runId) =>
        Directory.EnumerateFiles(stateDirectory, $"rejected-{runId}-all-*.jsonl").Any();

    private void Append(Record record)
    {
        CheckAvailable();
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None);
            stream.Seek(0, SeekOrigin.End);
            WriteLine(stream, record);
            Apply(record);
        }
        catch
        {
            // A write or flush can fail after reaching the disk. Only replay can establish what persisted.
            unavailable = true;
            throw;
        }
    }

    private void Apply(Record record)
    {
        switch (record)
        {
            case { Type: "begin", Id: { } id } when !LocalFinished && id != Guid.Empty && !entries.ContainsKey(id):
                string relative = record.Relative ?? DecodeRelative(record.RawRelative);
                if (relative.Length == 0)
                    break;
                entries.Add(id, new LedgerEntry(id, Limit(Run.Directory + @"\" + relative, 1024),
                    relative, "deleting", null, false));
                return;
            case { Type: "finish", Id: { } id, Status: { } status }
                when IsFinalStatus(status) && entries.TryGetValue(id, out var entry) && entry.Status == "deleting":
                entries[id] = entry with { Status = status, Reason = record.Reason };
                return;
            case { Type: "sent", Ids: { } ids }:
                foreach (var sentId in ids)
                {
                    if (!entries.TryGetValue(sentId, out var sent) || !IsFinalStatus(sent.Status))
                        throw new InvalidDataException("Sổ tạm đánh dấu đã gửi cho dòng chưa có kết quả.");
                    entries[sentId] = sent with { Sent = true };
                }
                return;
            case { Type: "local-finished" } when !LocalFinished && entries.Values.All(entry => IsFinalStatus(entry.Status)):
                LocalFinished = true;
                return;
            case { Type: "rejected", Id: { } id } when entries.TryGetValue(id, out var refused) &&
                !refused.Sent && IsFinalStatus(refused.Status) && !summaries.Contains(id) && rejected.Add(id):
                return;
            case { Type: "rejection-summary", Id: { } id, RejectedCount: { } count }
                when id != Guid.Empty && !entries.ContainsKey(id) && count == rejected.Count && count > reportedRejections:
                const string summary = "_ket-qua-bi-tu-choi";
                string reason = FormattableString.Invariant($"Có {count - reportedRejections} kết quả bị server từ chối, đang giữ trên máy.");
                entries.Add(id, new LedgerEntry(id, Limit(Run.Directory + @"\" + summary, 1024),
                    summary, "error", reason, false));
                summaries.Add(id);
                reportedRejections = count;
                return;
        }
        throw new InvalidDataException("Sổ tạm có dòng hoặc trạng thái không hợp lệ.");
    }

    private static string DecodeRelative(string? encoded)
    {
        if (encoded is null)
            throw new InvalidDataException("Sổ tạm thiếu tên tệp.");
        byte[] bytes = Convert.FromBase64String(encoded);
        if (bytes.Length % sizeof(char) != 0)
            throw new InvalidDataException("Tên tệp trong sổ tạm không hợp lệ.");
        return new string(MemoryMarshal.Cast<byte, char>(bytes));
    }

    private static string? EncodeInvalidUtf16(string value)
    {
        for (int i = 0; i < value.Length;)
        {
            if (!Rune.TryGetRuneAt(value, i, out Rune rune))
                return Convert.ToBase64String(MemoryMarshal.AsBytes(value.AsSpan()));
            i += rune.Utf16SequenceLength;
        }
        return null;
    }

    private static string Limit(string value, int limit)
    {
        if (value.Length <= limit)
            return value;
        if (char.IsSurrogatePair(value[limit - 1], value[limit]))
            limit--;
        return value[..limit];
    }

    private static bool IsFinalStatus(string status) => status is "deleted" or "skipped" or "error";

    private static string Timestamp() => DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ", System.Globalization.CultureInfo.InvariantCulture);

    private void CheckAvailable()
    {
        if (unavailable)
            throw new IOException("Cần mở lại sổ tạm trước khi ghi tiếp.");
    }

    private static void CheckRun(AssignedRun run)
    {
        if (!Guid.TryParseExact(run.Id, "D", out var id) || id == Guid.Empty || run.Version < 1 ||
            string.IsNullOrWhiteSpace(run.Directory))
            throw new InvalidDataException("Thông tin lượt dọn không hợp lệ.");
    }

    private static void WriteNew(string file, byte[] bytes) => WriteNew(file, stream =>
    {
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    });

    private static void WriteNew(string file, Action<FileStream> write)
    {
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(temporary, file);
        }
        finally { File.Delete(temporary); }
    }

    private static Record ReadRecord(ReadOnlySpan<byte> bytes) =>
        JsonSerializer.Deserialize<Record>(bytes, JsonOptions) ?? throw new InvalidDataException("Sổ tạm có dòng rỗng.");

    private static byte[] SerializeLine<T>(T row) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(row, JsonOptions) + "\n");

    private static void WriteLine<T>(FileStream stream, T row)
    {
        stream.Write(SerializeLine(row));
        stream.Flush(flushToDisk: true);
    }

    private sealed record Record(string Type, AssignedRun? Run = null, Guid? Id = null, string? Relative = null,
        string? RawRelative = null, string? Status = null, string? Reason = null, Guid[]? Ids = null, int? RejectedCount = null);
}
