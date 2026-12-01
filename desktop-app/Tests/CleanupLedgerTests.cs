using HccLongPhu;

internal static class CleanupLedgerTests
{
    public static void Run(Action<bool, string> check)
    {
        using var directory = new CleanupTestDirectory("cleanup-ledger-");
        string state = directory.PathOnDisk;
        var run = new AssignedRun(Guid.NewGuid().ToString(), 3, @"D:\MayQuet", true);
        check(CleanupLedger.Load(state) is null, "Cleanup ledger starts empty");
        Guid agent = CleanupLedger.AgentId(state);
        check(agent != Guid.Empty && CleanupLedger.AgentId(state) == agent, "Cleanup ledger agent identity persists");

        var ledger = CleanupLedger.Create(state, run);
        Guid sent = ledger.Begin("sent.txt");
        ledger.Finish(sent, "deleted", null);
        ledger.MarkSent([sent]);
        Guid still = ledger.Begin("still.txt");
        Guid missing = ledger.Begin("missing.txt");
        Guid unknown = ledger.Begin(@"other\unknown.txt");
        Guid ready = ledger.Begin("ready.txt");
        ledger.Finish(ready, "skipped", "Tệp đang mở.");
        const string invalidName = "scan-\ud800.txt";
        Guid unpaired = ledger.Begin(invalidName);
        ledger.Finish(unpaired, "skipped", "Tên không hợp lệ.");
        string longRelative = new string('a', 1050);
        Guid tooLong = ledger.Begin(longRelative);
        ledger.Finish(tooLong, "skipped", new string('x', 510));
        var original = ledger.Entries.ToArray();
        check(original.Single(e => e.Id == still).Status == "deleting", "Cleanup ledger writes pending record");

        string file = Directory.GetFiles(state, "*.jsonl").Single();
        File.AppendAllText(file, """{"type":"finish","id":""");
        ledger = CleanupLedger.Load(state)!;
        check(ledger.Run == run && !ledger.LocalFinished && ledger.Entries.SequenceEqual(original),
            "Cleanup ledger reopens preserving IDs, raw relative paths, status and sent markers");
        check(ledger.Entries.Single(e => e.Id == tooLong) is { Path.Length: 1024, Reason.Length: 500 },
            "Cleanup ledger caps wire path and reason");
        check(ledger.Entries.Single(e => e.Id == unpaired).Relative == invalidName,
            "Cleanup ledger preserves unmatched UTF-16 code units for replay");
        ledger.Reconcile(relative => relative switch
        {
            "still.txt" => true,
            "missing.txt" => false,
            _ => null,
        });
        ledger = CleanupLedger.Load(state)!;
        check(ledger.Entries.Single(e => e.Id == still) is
            { Status: "error", Reason: "App dừng trước khi xác nhận xóa. Tệp vẫn còn." }, "Cleanup ledger reconciles present");
        check(ledger.Entries.Single(e => e.Id == missing) is
            { Status: "deleted", Reason: "Đã đối chiếu khi mở lại app." }, "Cleanup ledger reconciles absent");
        check(ledger.Entries.Single(e => e.Id == unknown) is
            { Status: "error", Reason: "App dừng trước khi xác nhận xóa. Không kiểm tra được tệp." },
            "Cleanup ledger reconciles unavailable");
        check(ledger.Entries.Single(e => e.Id == ready) == original.Single(e => e.Id == ready) &&
              ledger.Entries.Single(e => e.Id == sent) == original.Single(e => e.Id == sent),
            "Cleanup ledger preserves resend payload and previously sent entries");

        int count = ledger.Entries.Count;
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            AssertIOException(() => ledger.Begin("must-not-start.txt"), check, "Cleanup ledger rejects Begin when disk write fails");
        check(ledger.Entries.Count == count, "Cleanup ledger excludes records that were not written");
        AssertIOException(() => CleanupLedger.Create(state, run), check, "Cleanup ledger will not replace an open run");
        ledger = CleanupLedger.Load(state)!;
        var quarantined = ledger.Quarantine(ledger.Entries.Where(e => e.Id == ready));
        check(File.Exists(quarantined) && Path.GetFileName(quarantined).StartsWith($"rejected-{run.Id}-", StringComparison.Ordinal) &&
              File.ReadAllText(quarantined).Contains(ready.ToString(), StringComparison.Ordinal),
            "Cleanup ledger stores rejected record for audit");
        ledger.MarkLocalFinished();
        ledger = CleanupLedger.Load(state)!;
        check(ledger.LocalFinished, "Cleanup ledger reopens as locally finished");
        ledger.Close();
        check(CleanupLedger.Load(state) is null && CleanupLedger.AgentId(state) == agent && File.Exists(quarantined),
            "Cleanup ledger closes active run and retains identity and quarantine");

        if (OperatingSystem.IsWindows())
        {
            using var fixture = new CleanupFixture();
            string separateState = Directory.CreateDirectory(Path.Combine(fixture.Root, "state")).FullName;
            var recovery = CleanupLedger.Create(separateState, run with { Directory = Path.Combine(fixture.Files, "absent") });
            Guid id = recovery.Begin("cannot-be-checked.txt");
            try
            {
                using var root = CleanupRoot.Open(recovery.Run.Directory, new([], []));
                recovery.Reconcile(root.Exists);
            }
            catch (CleanupPathException)
            {
                recovery.Reconcile(_ => null);
            }
            check(recovery.Entries.Single(e => e.Id == id).Status == "error",
                "Cleanup ledger does not infer deletion when root cannot be opened");
            fixture.MarkPassed();
        }
        directory.MarkPassed();
    }

    private static void AssertIOException(Action operation, Action<bool, string> check, string label)
    {
        bool threw = false;
        try { operation(); }
        catch (IOException) { threw = true; }
        check(threw, label);
    }
}
