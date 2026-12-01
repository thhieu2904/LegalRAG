using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HccLongPhu;

internal sealed record CleanupOptions(Uri Api, string Key, string StateDirectory, string? RequiredParent)
{
    internal static Uri? ParseApi(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return null;

        bool loopback = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(uri.DnsSafeHost, out var address) && IPAddress.IsLoopback(address);
        return loopback ? uri : null;
    }

    internal static bool ValidKey(string? value) => value is { Length: >= 1 and <= 512 } &&
        value.All(c => c is >= ' ' and <= '~');
}

internal sealed class CleanupAgent : IDisposable
{
    private const int BatchSize = 200;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RunPollInterval = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly CleanupOptions options;
    private readonly HttpClient http;
    private readonly TimeProvider time;
    private readonly Func<CleanupRoot, string, DateTimeOffset, DeleteOutcome> deleteFile;
    private readonly object lifecycle = new();
    private readonly CancellationTokenSource stopping = new();
    private ProtectedPaths? machine;
    private Thread? worker;
    private bool disposed;

    public CleanupAgent(CleanupOptions options, HttpMessageHandler? handler = null, TimeProvider? time = null,
        ProtectedPaths? machine = null, Func<CleanupRoot, string, DateTimeOffset, DeleteOutcome>? deleteFile = null)
    {
        if (CleanupOptions.ParseApi(options.Api.AbsoluteUri) is null || !CleanupOptions.ValidKey(options.Key))
            throw new ArgumentException("Cấu hình kết nối dọn thư mục không hợp lệ.", nameof(options));

        this.options = options;
        this.time = time ?? TimeProvider.System;
        this.machine = machine;
        this.deleteFile = deleteFile ?? ((root, relative, now) => root.Delete(relative, now));
        http = new HttpClient(handler ?? CreateHttpHandler(), disposeHandler: handler is null)
        {
            BaseAddress = options.Api,
            Timeout = TimeSpan.FromSeconds(8),
        };
        http.DefaultRequestHeaders.TryAddWithoutValidation("X-Cleanup-Agent-Key", options.Key);
    }

    internal static HttpClientHandler CreateHttpHandler() => new() { UseProxy = false, AllowAutoRedirect = false };

    public void Start()
    {
        lock (lifecycle)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (worker is not null || stopping.IsCancellationRequested)
                return;
            worker = new Thread(Run) { IsBackground = true, Name = "HccLongPhu.Cleanup" };
            worker.Start();
        }
    }

    public void Stop()
    {
        Thread? running;
        lock (lifecycle)
        {
            if (disposed)
                return;
            _ = stopping.CancelAsync();
            running = worker;
        }
        running?.Join(TimeSpan.FromSeconds(2));
    }

    public void Dispose()
    {
        Thread? running;
        lock (lifecycle)
        {
            if (disposed)
                return;
            disposed = true;
            _ = stopping.CancelAsync();
            running = worker;
            if (running is null || !running.IsAlive)
            {
                http.Dispose();
                stopping.Dispose();
                return;
            }
        }
        running.Join(TimeSpan.FromSeconds(2));
    }

    private void Run()
    {
        var cancel = stopping.Token;
        try
        {
            var name = @"Global\HccLongPhu.Cleanup";
            if (options.RequiredParent is not null)
            {
                string state = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.StateDirectory)).ToUpperInvariant();
                name += "." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
            }

            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    using var mutex = new Mutex(false, name);
                    bool owner;
                    try { owner = mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { owner = true; }
                    if (owner)
                    {
                        try { RunOwned(cancel); }
                        finally { mutex.ReleaseMutex(); }
                    }
                }
                catch (Exception) { /* Retry acquiring the mutex on the next cycle. */ }
                cancel.WaitHandle.WaitOne(PollInterval);
            }
        }
        finally
        {
            lock (lifecycle)
            {
                worker = null;
                if (disposed)
                {
                    http.Dispose();
                    stopping.Dispose();
                }
            }
        }
    }

    private void RunOwned(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try { Step(cancel); }
            catch (Exception) { /* Future cycles retry from the persistent ledger. */ }
            cancel.WaitHandle.WaitOne(PollInterval);
        }
    }

    internal void Step(CancellationToken cancel)
    {
        try { Work(cancel); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CleanupPathException) { }
    }

    private void Work(CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        machine ??= CleanupMachine.Read();
        Guid agent = CleanupLedger.AgentId(options.StateDirectory);
        var ledger = CleanupLedger.Load(options.StateDirectory);
        if (ledger is not null)
        {
            Reconcile(ledger);
            switch (Flush(agent, ledger, cancel))
            {
                case FlushState.Retry: return;
                case FlushState.Closed: ledger = null; break;
            }
        }

        var settings = Poll(agent, null, cancel)?.Settings;
        if (settings is not { Version: > 0, Directory: { Length: > 0 } directory })
            return;

        using var root = OpenForValidation(directory, out var invalid);
        (int count, string? reason) = root?.Validate(settings.IncludeSubdirectories) ?? (0, invalid);
        var validation = reason is null
            ? new Validation(settings.Version, "valid", count, null)
            : new Validation(settings.Version, "invalid", null, reason);
        var lastPoll = time.GetUtcNow();
        var reply = Poll(agent, validation, cancel);
        if (reply?.Settings != settings)
            return;

        var run = reply.Run;
        if (ledger is not null && ledger.Run != run)
        {
            if (ledger.Run.Version == settings.Version && validation.State == "invalid")
                return;
            ledger.Close();
            ledger = null;
        }
        if (root is null || validation.State != "valid" || !Matches(settings, run))
            return;
        if (ledger is null && CleanupLedger.IsQuarantined(options.StateDirectory, run!.Id))
            return;

        ledger ??= CleanupLedger.Create(options.StateDirectory, run!);
        var processed = ledger.ProcessedRelatives();
        // CleanupRoot returns a fully validated list before the first destructive operation.
        var candidates = root.Enumerate(settings.IncludeSubdirectories);
        foreach (var candidate in candidates)
        {
            cancel.ThrowIfCancellationRequested();
            if (!processed.Add(candidate.Relative))
                continue;
            var now = time.GetUtcNow();
            if (now < lastPoll || now - lastPoll >= RunPollInterval)
            {
                lastPoll = now;
                reply = Poll(agent, validation, cancel);
                if (reply?.Settings != settings || reply.Run != ledger.Run)
                {
                    Flush(agent, ledger, cancel);
                    return;
                }
                now = time.GetUtcNow();
            }

            cancel.ThrowIfCancellationRequested();
            Guid id = ledger.Begin(candidate.Relative);
            var outcome = Delete(root, ledger.Run.Directory, candidate, now);
            ledger.Finish(id, outcome.Status, outcome.Reason);
        }

        cancel.ThrowIfCancellationRequested();
        ledger.MarkLocalFinished();
        Flush(agent, ledger, cancel);
    }

    private static bool Matches(Settings settings, AssignedRun? run) =>
        run is not null && Guid.TryParseExact(run.Id, "D", out var id) && id != Guid.Empty &&
        run.Version == settings.Version && run.Directory == settings.Directory &&
        run.IncludeSubdirectories == settings.IncludeSubdirectories;

    private DeleteOutcome Delete(CleanupRoot root, string directory, FoundEntry candidate, DateTimeOffset now)
    {
        if ((long)directory.Length + 1 + candidate.Relative.Length > 1024)
            return new("skipped", "Đường dẫn dài hơn 1024 ký tự.");
        try
        {
            return candidate.Kind switch
            {
                EntryKind.File => deleteFile(root, candidate.Relative, now),
                EntryKind.Link => new("skipped", "Là liên kết (symlink hoặc junction)."),
                EntryKind.Special => new("skipped", "Tệp hoặc thư mục đặc biệt (reparse point)."),
                EntryKind.UnreadableDirectory => new("error", "Không đọc được thư mục con."),
                _ => new("error", "Không xác định được loại tệp."),
            };
        }
        catch (Exception)
        {
            return new("error", "Có lỗi khi xử lý tệp.");
        }
    }

    private void Reconcile(CleanupLedger ledger)
    {
        if (!ledger.Entries.Any(entry => entry.Status == "deleting"))
            return;
        using var root = OpenForValidation(ledger.Run.Directory, out _);
        ledger.Reconcile(relative => root?.Exists(relative));
    }

    private CleanupRoot? OpenForValidation(string directory, out string? reason)
    {
        CleanupRoot? root = null;
        try
        {
            RequireQaParent(directory);
            root = CleanupRoot.Open(directory, machine!);
            RequireQaParent(root.RealDirectory);
            reason = null;
            return root;
        }
        catch (CleanupPathException error)
        {
            root?.Dispose();
            reason = error.Message;
            return null;
        }
    }

    private void RequireQaParent(string directory)
    {
        if (options.RequiredParent is { } parent &&
            !CleanupPathPolicy.IsInside(parent, directory.Trim().Replace('/', '\\')))
            throw new CleanupPathException("Thư mục nằm ngoài vùng thử nghiệm của app.");
    }

    private PollReply? Poll(Guid agent, Validation? validation, CancellationToken cancel) =>
        Post<PollReply>("cleanup-agent/poll", new { AgentId = agent, Validation = validation }, cancel).Body;

    private FlushState Flush(Guid agent, CleanupLedger ledger, CancellationToken cancel)
    {
        var batches = ledger.Pending(summary: false).Chunk(BatchSize).ToArray();
        for (int i = 0; i < batches.Length; i++)
        {
            var rows = batches[i];
            bool complete = ledger.LocalFinished && i == batches.Length - 1 && !ledger.HasPendingSummary;
            var result = SendBatch(agent, ledger, rows, complete, cancel);
            if (result == SendState.Accepted)
            {
                if (!complete)
                    continue;
                ledger.Close();
                return FlushState.Closed;
            }
            if (result == SendState.Rejected)
                result = RetryIndividually(agent, ledger, rows, cancel);
            if (result != SendState.Accepted)
                return HandleFailure(ledger, result);
        }

        ledger.RecordRejectionSummary();
        var summaries = ledger.Pending(summary: true).ToArray();
        for (int i = 0; i < summaries.Length; i++)
        {
            bool complete = ledger.LocalFinished && i == summaries.Length - 1;
            var result = SendBatch(agent, ledger, [summaries[i]], complete, cancel);
            if (result != SendState.Accepted)
                return HandleFailure(ledger, result);
            if (complete)
            {
                ledger.Close();
                return FlushState.Closed;
            }
        }

        if (!ledger.LocalFinished)
            return FlushState.Active;
        var final = SendBatch(agent, ledger, [], true, cancel);
        if (final != SendState.Accepted)
            return HandleFailure(ledger, final);
        ledger.Close();
        return FlushState.Closed;
    }

    private SendState RetryIndividually(Guid agent, CleanupLedger ledger, LedgerEntry[] rows, CancellationToken cancel)
    {
        foreach (var row in rows)
        {
            var result = SendBatch(agent, ledger, [row], false, cancel);
            if (result == SendState.Rejected)
                ledger.Reject(row);
            else if (result != SendState.Accepted)
                return result;
        }
        return SendState.Accepted;
    }

    private static FlushState HandleFailure(CleanupLedger ledger, SendState result)
    {
        if (result is SendState.UnknownRun or SendState.Rejected)
        {
            ledger.QuarantineAll();
            return FlushState.Closed;
        }
        return FlushState.Retry;
    }

    private SendState SendBatch(Guid agent, CleanupLedger ledger, LedgerEntry[] rows, bool complete, CancellationToken cancel)
    {
        var payload = new { AgentId = agent, Entries = rows.Select(row => new { row.Id, row.Path, row.Status, row.Reason }), Complete = complete };
        var (status, reply) = Post<ResultsReply>($"cleanup-agent/runs/{ledger.Run.Id}/results", payload, cancel);
        if (status == HttpStatusCode.NotFound)
            return SendState.UnknownRun;
        if (status is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            return SendState.Rejected;
        if (reply?.Accepted is null || (complete && !reply.Complete) ||
            !reply.Accepted.ToHashSet().SetEquals(rows.Select(row => row.Id)))
            return SendState.Retry;
        ledger.MarkSent(reply.Accepted);
        return SendState.Accepted;
    }

    private (HttpStatusCode Status, T? Body) Post<T>(string route, object payload, CancellationToken cancel)
        where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(payload, options: JsonOptions) };
            using var response = http.SendAsync(request, cancel).GetAwaiter().GetResult();
            var body = response.IsSuccessStatusCode
                ? response.Content.ReadFromJsonAsync<T>(JsonOptions, cancel).GetAwaiter().GetResult()
                : null;
            return (response.StatusCode, body);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException ||
                                      error is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return default;
        }
    }

    private sealed record Settings(int Version, string? Directory, bool IncludeSubdirectories);
    private sealed record Validation(int Version, string State, int? FileCount, string? Reason);
    private sealed record PollReply(Settings? Settings, AssignedRun? Run);
    private sealed record ResultsReply(Guid[]? Accepted, bool Complete);
    private enum SendState { Accepted, Retry, Rejected, UnknownRun }
    private enum FlushState { Active, Closed, Retry }
}
