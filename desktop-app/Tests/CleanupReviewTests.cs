using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HccLongPhu;
using Microsoft.Win32.SafeHandles;

[SupportedOSPlatform("windows")]
internal static class CleanupReviewTests
{
    internal static void Run(Action<bool, string> check)
    {
        var failures = new List<Exception>();
        RunCase(MissingRoot, "review 1 - unreadable root raises");
        RunCase(ProtectedChildren, "review 2 - recheck protected children before deletion");
        RunCase(InvalidTimestamp, "review 3 - out-of-range Win32 timestamp skips");
        RunCase(() => CorruptLedger("not a record\n"), "review 4 - preserve malformed ledger JSON");
        RunCase(() => CorruptLedger(null), "review 4 - preserve malformed ledger base64");
        RunCase(CorruptIdentity, "review 4 - preserve and regenerate invalid agent ID");
        RunCase(LockedState, "review 4 - retry a locked ledger without moving it");
        RunCase(FixtureCleanup, "review 6 - passing fixture removed");
        if (failures.Count > 0)
            throw new AggregateException(failures);

        void RunCase(Action test, string name)
        {
            try { test(); check(true, name); }
            catch (Exception exception)
            {
                Console.WriteLine($"FAIL {name}: {exception.GetType().Name}: {exception.Message}");
                failures.Add(exception);
            }
        }
    }

    private static void MissingRoot()
    {
        using var fixture = new CleanupFixture();
        using var root = CleanupRoot.Open(fixture.Files, new([], []));
        if (root.Validate(false).InvalidReason is not null)
            throw new InvalidOperationException("Fixture initially unavailable.");
        // The root handle intentionally prevents renaming it. Redirect only the test's enumeration
        // path to reproduce Win32's missing-directory failure after successful validation.
        EnumerationPath(root) = fixture.Extended("absent");
        RequirePathFailure(() => root.Enumerate(false).ToArray());
        fixture.MarkPassed();
    }

    private static void ProtectedChildren()
    {
        using var fixture = new CleanupFixture();
        fixture.WriteOld("must-stay.txt", DateTimeOffset.UtcNow);
        using var root = CleanupRoot.Open(fixture.Files, new([], []));
        if (root.Validate(true).InvalidReason is not null)
            throw new InvalidOperationException("Fixture initially invalid.");
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Files, "nested")).FullName;
        foreach (string protectedName in new[] { ".git", ".ssh", ".docker" })
        {
            string child = Directory.CreateDirectory(Path.Combine(folder, protectedName)).FullName;
            RequirePathFailure(() => root.Enumerate(true).ToArray());
            Directory.Delete(child);
        }
        if (!File.Exists(Path.Combine(fixture.Files, "must-stay.txt")))
            throw new InvalidOperationException("Fixture file did not survive validation.");
        fixture.MarkPassed();
    }

    private static void InvalidTimestamp()
    {
        using var fixture = new CleanupFixture();
        const string file = "invalid-time.txt";
        var now = DateTimeOffset.UtcNow;
        fixture.WriteOld(file, now);
        using (SafeFileHandle handle = File.OpenHandle(fixture.Extended(file), FileMode.Open, FileAccess.Write))
        {
            long beyondDateTime = DateTime.MaxValue.ToFileTimeUtc() + 1;
            if (!SetFileTime(handle, in beyondDateTime, IntPtr.Zero, in beyondDateTime))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        using var root = CleanupRoot.Open(fixture.Files, new([], []));
        if (root.Delete(file, now) != new DeleteOutcome("skipped", "Thời gian tệp không hợp lệ.") ||
            !File.Exists(fixture.Extended(file)))
            throw new InvalidOperationException("An invalid time must leave the file in place with a reason.");
        fixture.MarkPassed();
    }

    private static void CorruptLedger(string? invalidLine)
    {
        using var fixture = new CleanupFixture();
        CleanupLedger.Create(fixture.Files, new(Guid.NewGuid().ToString(), 1, fixture.Outside, false));
        string path = Path.Combine(fixture.Files, "active.jsonl");
        File.AppendAllText(path, invalidLine ?? $"{{\"Type\":\"begin\",\"Id\":\"{Guid.NewGuid()}\",\"RawRelative\":\"!\"}}\n");
        byte[] invalid = File.ReadAllBytes(path);
        if (CleanupLedger.Load(fixture.Files) is not null || File.Exists(path) ||
            !File.ReadAllBytes(Directory.GetFiles(fixture.Files, "corrupt-*.jsonl").Single()).SequenceEqual(invalid))
            throw new InvalidOperationException("The whole corrupt ledger must survive byte for byte.");
        fixture.MarkPassed();
    }

    private static void CorruptIdentity()
    {
        using var fixture = new CleanupFixture();
        string path = Path.Combine(fixture.Files, "agent-id");
        File.WriteAllText(path, "invalid ID");
        Guid id = CleanupLedger.AgentId(fixture.Files);
        if (id == Guid.Empty || CleanupLedger.AgentId(fixture.Files) != id ||
            File.ReadAllText(Directory.GetFiles(fixture.Files, "corrupt-agent-id-*").Single()) != "invalid ID")
            throw new InvalidOperationException("The corrupt identity must survive and the new one must persist.");
        fixture.MarkPassed();
    }

    private static void LockedState()
    {
        using var fixture = new CleanupFixture();
        CleanupLedger.Create(fixture.Files, new(Guid.NewGuid().ToString(), 1, fixture.Outside, false));
        string path = Path.Combine(fixture.Files, "active.jsonl");
        using var locked = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try { CleanupLedger.Load(fixture.Files); }
        catch (IOException exception) when ((exception.HResult & 0xFFFF) is 32 or 33)
        {
            if (File.Exists(path) && Directory.GetFiles(fixture.Files, "corrupt-*").Length == 0)
            {
                fixture.MarkPassed();
                return;
            }
        }
        throw new InvalidOperationException("A sharing error must leave the ledger in place for retry.");
    }

    private static void FixtureCleanup()
    {
        var fixture = new CleanupFixture();
        string root = fixture.Root;
        fixture.WriteOld("sample.txt", DateTimeOffset.UtcNow);
        fixture.MarkPassed();
        fixture.Dispose();
        if (Directory.Exists(root))
            throw new InvalidOperationException("Fixture remained after a successful test.");
    }

    private static void RequirePathFailure(Action enumerate)
    {
        try { enumerate(); }
        catch (CleanupPathException) { return; }
        throw new InvalidOperationException("Enumeration returned normally.");
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "extendedRoot")]
    private static extern ref string EnumerationPath(CleanupRoot root);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileTime(SafeFileHandle handle, in long creation, IntPtr access, in long write);
}
