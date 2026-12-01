using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Text.Json;
using HccLongPhu;

[SupportedOSPlatform("windows")]
internal static class CleanupAgentTests
{
    internal static void Run(Action<bool, string> check)
    {
        WithRun(1, (fixture, server, clock) =>
        {
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(server.Complete && server.Audit.Count == 1 && !File.Exists(fixture.Extended("f0000.txt")),
                "Cleanup agent deletes one file and acknowledges complete");
        });
        WithRun(0, (fixture, server, clock) =>
        {
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(server.Complete && server.Batches.SequenceEqual([0]), "Cleanup agent completes an empty run");
        });
        WithRun(450, (fixture, server, clock) =>
        {
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(server.Complete && server.Audit.Count == 450 && server.Batches.SequenceEqual([200, 200, 50]),
                "Cleanup agent batches 450 results into 200, 200, 50");
        });
        WithRun(1, (fixture, server, clock) =>
        {
            server.LoseCompletion = true;
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(CleanupLedger.Load(State(fixture))?.LocalFinished == true, "Cleanup agent saves unacknowledged completion");
            agent.Step(default);
            check(server.Audit.Count == 1 && server.Batches.SequenceEqual([1, 1]) && CleanupLedger.Load(State(fixture)) is null,
                "Cleanup agent retries lost completion without duplicate");
        });
        WithRun(3, (fixture, server, clock) =>
        {
            using var cancel = new CancellationTokenSource();
            using (var first = NewAgent(fixture, server, clock, (root, relative, now) =>
                   {
                       var result = root.Delete(relative, now);
                       cancel.Cancel();
                       return result;
                   }))
            {
                try { first.Step(cancel.Token); }
                catch (OperationCanceledException) { }
            }
            var previous = CleanupLedger.Load(State(fixture))!.Entries.Single();
            // Recreate the same name to make a duplicate deletion attempt observable.
            fixture.WriteOld(previous.Relative, clock.GetUtcNow());
            using var resumed = NewAgent(fixture, server, clock);
            resumed.Step(default);
            check(server.Complete && server.Audit.Count == 3 && server.Audit.ContainsKey(previous.Id) &&
                  File.Exists(fixture.Extended(previous.Relative)),
                "Cleanup agent resumes with one set of processed relative names and preserves a recreated file");
        });

        foreach (string interruption in new[] { "version", "network", "different run after sleep" })
            WithRun(3, (fixture, server, clock) =>
            {
                using var agent = NewAgent(fixture, server, clock, (root, relative, now) =>
                {
                    var outcome = root.Delete(relative, now);
                    clock.Advance(interruption == "different run after sleep" ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(6));
                    if (interruption == "version")
                    {
                        server.Version++;
                        server.Directory = Path.Combine(fixture.Files, "does-not-exist");
                    }
                    else if (interruption == "network")
                        server.Offline = true;
                    else
                        server.RunId = Guid.NewGuid();
                    return outcome;
                });
                agent.Step(default);
                check(Directory.GetFiles(fixture.Files).Length == 2 && !server.Complete,
                    $"Cleanup agent stops before next file on {interruption}");
                if (interruption == "version")
                {
                    agent.Step(default);
                    int send = server.Events.IndexOf("partial-results");
                    int report = server.Events.IndexOf("validation-2-invalid");
                    check(send >= 0 && report > send, "Cleanup agent sends partial results before reporting new invalid version");
                }
                if (interruption == "network")
                    check(CleanupLedger.Load(State(fixture))?.Entries.Count == 1,
                        "Cleanup agent retains partial results during network failure");
            });

        foreach (var (code, name) in new[]
                 {
                     (HttpStatusCode.Unauthorized, "401"), (HttpStatusCode.Found, "302"),
                     (HttpStatusCode.ServiceUnavailable, "initial disconnect"),
                 })
            WithRun(1, (fixture, server, clock) =>
            {
                server.PollStatus = code;
                using var agent = NewAgent(fixture, server, clock);
                agent.Step(default);
                check(server.Polls == 1 && File.Exists(fixture.Extended("f0000.txt")) && server.Batches.Count == 0,
                    $"Cleanup agent leaves files on {name}");
            });
        using (var transport = CleanupAgent.CreateHttpHandler())
            check(!transport.UseProxy && !transport.AllowAutoRedirect, "Cleanup production transport disables proxy and redirects");

        foreach (var code in new[] { HttpStatusCode.NotFound, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity })
            WithRun(3, (fixture, server, clock) =>
            {
                server.ResultRejection = code;
                using var agent = NewAgent(fixture, server, clock);
                agent.Step(default);
                int requests = server.Batches.Count;
                agent.Step(default);
                bool archived = Directory.GetFiles(State(fixture), "rejected-*.jsonl").Length > 0;
                check(archived && requests == server.Batches.Count && CleanupLedger.Load(State(fixture)) is null,
                    $"Cleanup agent archives HTTP {(int)code} without result-loop replay");
                if (code != HttpStatusCode.NotFound)
                    check(server.Complete && server.Audit.Count == 3 && server.Audit.Values.Any(row =>
                        row.Status == "error" && row.Path.EndsWith(@"\_ket-qua-bi-tu-choi", StringComparison.Ordinal) &&
                        row.Reason == "Có 1 kết quả bị server từ chối, đang giữ trên máy."),
                        $"Cleanup agent sends rejection summary for HTTP {(int)code}");
            });
        WithRun(3, (fixture, server, clock) =>
        {
            server.ResultRejection = HttpStatusCode.UnprocessableEntity;
            server.RejectSummary = true;
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            int attempted = server.Batches.Count;
            agent.Step(default);
            check(!server.Complete && server.Audit.Count == 2 && server.Batches.Count == attempted &&
                  Directory.GetFiles(State(fixture), "rejected-*.jsonl").Length == 2,
                "Cleanup agent archives the complete ledger when its summary is rejected");
        });
        foreach (var code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
            WithRun(1, (fixture, server, clock) =>
            {
                server.ResultStatus = code;
                using var agent = NewAgent(fixture, server, clock);
                agent.Step(default);
                int polls = server.Polls;
                agent.Step(default);
                check(CleanupLedger.Load(State(fixture)) is not null && server.Polls == polls,
                    $"Cleanup agent blocks new work while results get HTTP {(int)code}");
            });
        WithRun(2, (fixture, server, clock) =>
        {
            server.BeforeClaim = () =>
            {
                var run = new AssignedRun(server.RunId.ToString(), server.Version, fixture.Files, true);
                CleanupLedger.Create(State(fixture), run);
            };
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(Directory.GetFiles(fixture.Files).Length == 2 && server.Batches.Count == 0,
                "Cleanup agent stops when it cannot create a writable ledger");
        });
        WithRun(3, (fixture, server, clock) =>
        {
            using var agent = NewAgent(fixture, server, clock, (root, path, time) =>
            {
                var outcome = root.Delete(path, time);
                server.HoldOpen = File.Open(Path.Combine(State(fixture), "active.jsonl"),
                    FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return outcome;
            });
            agent.Step(default);
            check(Directory.GetFiles(fixture.Files).Length == 2 && server.Batches.Count == 0,
                "Cleanup agent stops before the next file when persisting a result fails");
        });

        WithRun(3, (fixture, server, clock) =>
        {
            using var agent = NewAgent(fixture, server, clock, (root, path, time) => path == "f0000.txt"
                ? throw new InvalidOperationException()
                : root.Delete(path, time));
            agent.Step(default);
            check(server.Complete && Directory.GetFiles(fixture.Files).Length == 1 &&
                  server.Audit.Values.Count(row => row.Status == "error") == 1,
                "Cleanup review 3 agent records unexpected file failure and continues");
        });
        WithRun(1, (fixture, server, clock) =>
        {
            server.BeforeClaim = () => Directory.CreateDirectory(Path.Combine(fixture.Files, ".git"));
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(!server.Complete && server.Audit.Count == 0 && File.Exists(fixture.Extended("f0000.txt")) &&
                  CleanupLedger.Load(State(fixture))?.LocalFinished == false,
                "Cleanup agent leaves local run incomplete if protected names appear after validation");
            agent.Step(default);
            check(server.Events.Contains("validation-1-invalid"), "Cleanup agent reports invalid on the next poll");
        });
        WithRun(0, (fixture, server, clock) =>
        {
            fixture.WriteOldAbsolute(Path.Combine(fixture.Outside, "keep.txt"), clock.GetUtcNow());
            server.Directory = fixture.Outside;
            using var agent = NewAgent(fixture, server, clock);
            agent.Step(default);
            check(!server.Complete && server.Events.Contains("validation-1-invalid") &&
                  File.Exists(Path.Combine(fixture.Outside, "keep.txt")), "Cleanup QA scope refuses a directory outside files");
        });
    }

    private static string State(CleanupFixture fixture) => Path.Combine(fixture.Root, "state");

    private static CleanupAgent NewAgent(CleanupFixture fixture, FakeServer server, FakeClock time,
        Func<CleanupRoot, string, DateTimeOffset, DeleteOutcome>? delete = null) =>
        new(new(new Uri("http://localhost:19001"), new string('x', 16), State(fixture), fixture.Files),
            server, time, new([], []), delete);

    private static void WithRun(int files, Action<CleanupFixture, FakeServer, FakeClock> test)
    {
        using var fixture = new CleanupFixture();
        var time = new FakeClock();
        for (int i = 0; i < files; i++)
            fixture.WriteOld($"f{i:0000}.txt", time.GetUtcNow());
        using var server = new FakeServer(fixture.Files);
        try { test(fixture, server, time); }
        finally { server.HoldOpen?.Dispose(); }
        fixture.MarkPassed();
    }

    private sealed record AuditRow(string Path, string Status, string? Reason);

    private sealed class FakeServer(string directory) : HttpMessageHandler
    {
        public string Directory { get; set; } = directory;
        public Guid RunId { get; set; } = Guid.NewGuid();
        public int Version { get; set; } = 1;
        public bool Complete { get; private set; }
        public bool Offline { get; set; }
        public bool LoseCompletion { get; set; }
        public bool RejectSummary { get; set; }
        public HttpStatusCode PollStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode ResultStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode? ResultRejection { get; set; }
        public Action? BeforeClaim { get; set; }
        public IDisposable? HoldOpen { get; set; }
        public int Polls { get; private set; }
        public List<int> Batches { get; } = [];
        public List<string> Events { get; } = [];
        public Dictionary<Guid, AuditRow> Audit { get; } = [];
        private bool archivedOwnership;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (Offline)
                throw new HttpRequestException();
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancel));
            var body = json.RootElement;
            if (request.RequestUri!.AbsolutePath == "/cleanup-agent/poll")
            {
                Polls++;
                if (PollStatus != HttpStatusCode.OK)
                {
                    var failed = new HttpResponseMessage(PollStatus);
                    if (PollStatus == HttpStatusCode.Found)
                        failed.Headers.Location = new Uri("https://example.org/");
                    return failed;
                }
                var settings = new { version = Version, directory = Directory, include_subdirectories = true };
                object? run = null;
                if (body.TryGetProperty("validation", out var report) && report.ValueKind == JsonValueKind.Object)
                {
                    int version = report.GetProperty("version").GetInt32();
                    string? state = report.GetProperty("state").GetString();
                    Events.Add($"validation-{version}-{state}");
                    if (!Complete && !archivedOwnership && version == Version && state == "valid")
                    {
                        var before = BeforeClaim;
                        BeforeClaim = null;
                        before?.Invoke();
                        run = new { id = RunId, version, directory = Directory, include_subdirectories = true };
                    }
                }
                return Ok(new { settings, run });
            }

            if (!request.RequestUri.AbsolutePath.EndsWith("/results", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected endpoint.");
            var rows = body.GetProperty("entries").EnumerateArray().ToArray();
            Batches.Add(rows.Length);
            if (ResultStatus != HttpStatusCode.OK)
                return new HttpResponseMessage(ResultStatus);
            if (ResultRejection == HttpStatusCode.NotFound)
            {
                archivedOwnership = true;
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            if (ResultRejection is { } rejection && rows.Any(row =>
                row.GetProperty("path").GetString()!.EndsWith(@"\f0000.txt", StringComparison.Ordinal) ||
                (RejectSummary && row.GetProperty("path").GetString()!.EndsWith(@"\_ket-qua-bi-tu-choi", StringComparison.Ordinal))))
            {
                return new HttpResponseMessage(rejection);
            }
            var ids = new List<Guid>();
            foreach (var row in rows)
            {
                var id = row.GetProperty("id").GetGuid();
                var audit = new AuditRow(row.GetProperty("path").GetString()!, row.GetProperty("status").GetString()!,
                    row.TryGetProperty("reason", out var reason) ? reason.GetString() : null);
                if (!Audit.TryAdd(id, audit) && Audit[id] != audit)
                    return new HttpResponseMessage(HttpStatusCode.Conflict);
                ids.Add(id);
            }
            bool complete = body.GetProperty("complete").GetBoolean();
            if (complete)
            {
                Complete = true;
                if (LoseCompletion)
                {
                    LoseCompletion = false;
                    throw new HttpRequestException();
                }
            }
            else
                Events.Add("partial-results");
            return Ok(new { accepted = ids, complete = Complete });
        }

        private static HttpResponseMessage Ok<T>(T response) => new(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
    }

    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
