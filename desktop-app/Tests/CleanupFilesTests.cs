using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HccLongPhu;

[SupportedOSPlatform("windows")]
internal static class CleanupFilesTests
{
    internal static void Run(Action<bool, string> check)
    {
        using var fixture = new CleanupFixture();
        using var root = CleanupRoot.Open(fixture.Files, new([], []));
        var now = DateTimeOffset.UtcNow;
        var longFolder = new string('x', 125) + @"\" + new string('y', 125);
        string longFile = longFolder + @"\long.txt";
        const string loneSurrogate = "name-\ud800.txt";

        foreach (string name in new[] { "ordinary.txt", "readonly.txt", "a.", "a", longFile, "locked.txt",
                     "shared.txt", "future.txt", "desktop.ini", "Thumbs.db", @"swap\sentinel.txt", loneSurrogate })
            fixture.WriteOld(name, now);
        File.WriteAllText(Path.Combine(fixture.Files, "new.txt"), "Synthetic QA file");
        File.SetAttributes(fixture.Extended("readonly.txt"), FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(fixture.Extended("future.txt"), now.UtcDateTime.AddHours(1));
        Directory.CreateDirectory(Path.Combine(fixture.Files, "empty"));
        Directory.CreateDirectory(Path.Combine(fixture.Outside, "nested"));
        fixture.WriteOldAbsolute(Path.Combine(fixture.Outside, "sentinel.txt"), now);
        bool junction = fixture.TryJunction("jump", fixture.Outside);
        now = DateTimeOffset.UtcNow;

        var entries = root.Enumerate(true).ToArray();
        if (junction)
            check(entries.Any(e => e.Relative == "jump" && e.Kind == EntryKind.Link) &&
                  !entries.Any(e => e.Relative.StartsWith("jump\\", StringComparison.Ordinal)),
                "Cleanup lists junction without traversing");
        else
            Console.WriteLine("NOT RUN Cleanup junction traversal, skip and replacement (fixture unavailable).");
        check(entries.Any(e => e.Relative == loneSurrogate) && entries.Any(e => e.Relative == longFile),
            "Cleanup enumeration preserves long path and raw UTF-16");
        check(root.Validate(true) == (entries.Count(e => e.Kind == EntryKind.File), null),
            "Cleanup validation counts file entries only");
        check(root.Exists("ordinary.txt") == true && root.Exists("absent.txt") == false &&
              root.Exists(@"absent\file.txt") is null, "Cleanup distinguishes absence from missing parent");

        foreach (string name in new[] { "ordinary.txt", "readonly.txt", "a.", longFile })
            check(root.Delete(name, now).Status == "deleted" && !File.Exists(fixture.Extended(name)),
                $"Cleanup deletes {name}");
        check(File.Exists(fixture.Extended("a")), "Cleanup preserves a when it deletes a.");
        check(Directory.Exists(Path.Combine(fixture.Files, "empty")), "Cleanup preserves empty directory");

        using (File.Open(fixture.Extended("locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            CheckSkip("locked.txt", "Tệp đang mở");
        using (File.Open(fixture.Extended("shared.txt"), FileMode.Open, FileAccess.Read,
                   FileShare.Read | FileShare.Write | FileShare.Delete))
            CheckSkip("shared.txt", "Tệp đang mở");
        CheckSkip("new.txt", "10 phút");
        CheckSkip("future.txt", "tương lai");
        CheckSkip("desktop.ini", "hệ thống");
        CheckSkip("Thumbs.db", "hệ thống");
        if (junction)
            CheckSkip("jump", "liên kết");
        CheckSkip(loneSurrogate, "UTF-16", "tên có surrogate lẻ");
        check(root.Enumerate(false).Any(e => e.Relative == loneSurrogate), "Cleanup preserves raw UTF-16 file");

        check(entries.Any(e => e.Relative == @"swap\sentinel.txt"), "Cleanup lists child before replacement");
        if (junction)
        {
            Directory.Move(Path.Combine(fixture.Files, "swap"), Path.Combine(fixture.Root, "original-swap"));
            check(fixture.TryJunction("swap", fixture.Outside), "Cleanup creates replacement junction");
            check(root.Delete(@"swap\sentinel.txt", now).Status is "skipped" or "error" &&
                  File.Exists(Path.Combine(fixture.Outside, "sentinel.txt")),
                "Cleanup preserves external sentinel when child becomes a junction");
            check(root.Exists(@"swap\sentinel.txt") is null, "Cleanup reconciliation cannot follow junction");
        }

        Directory.CreateDirectory(Path.Combine(fixture.Files, "nested", ".git"));
        check(root.Validate(false).InvalidReason is null && root.Validate(true).InvalidReason is not null,
            "Cleanup checks protected children only during recursive validation");
        Directory.Delete(Path.Combine(fixture.Files, "nested", ".git"));
        using (fixture.LockSubdirectory("empty"))
        {
            var lockedEntries = root.Enumerate(true).ToArray();
            check(lockedEntries.Count(e => e.Relative == "empty" && e.Kind == EntryKind.UnreadableDirectory) == 1 &&
                  lockedEntries.Any(e => e.Relative == "a"), "Cleanup records unreadable directory and continues");
        }

        foreach (var (tag, expected) in new (uint, EntryKind)[]
                 {
                     (0xA000000C, EntryKind.Link), (0xA0000003, EntryKind.Link), (0x9000001A, EntryKind.File),
                     (0x9000601A, EntryKind.File), (0x80000023, EntryKind.Special),
                 })
            check(CleanupRoot.ClassifyReparseTag(tag) == expected, $"Cleanup classifies reparse tag 0x{tag:X8}");

        bool symlink = false;
        try
        {
            File.CreateSymbolicLink(Path.Combine(fixture.Files, "symlink"), Path.Combine(fixture.Outside, "sentinel.txt"));
            symlink = true;
        }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 5 or 1314 or 50)
        {
            Console.WriteLine("NOT RUN Cleanup file symlink (Windows permission or filesystem support).");
        }
        catch (UnauthorizedAccessException)
        {
            Console.WriteLine("NOT RUN Cleanup file symlink (Windows access denied).");
        }
        if (symlink)
            CheckSkip("symlink", "liên kết");
        fixture.MarkPassed();

        void CheckSkip(string relative, string reason, string? label = null)
        {
            var outcome = root.Delete(relative, now);
            check(outcome.Status == "skipped" && outcome.Reason?.Contains(reason, StringComparison.OrdinalIgnoreCase) == true,
                $"Cleanup skips {label ?? relative} with reason (actual: {outcome.Status}, {outcome.Reason})");
        }
    }
}

[SupportedOSPlatform("windows")]
internal sealed class CleanupFixture : IDisposable
{
    private readonly CleanupTestDirectory directory = new("cleanup-policy-");
    public string Root => directory.PathOnDisk;
    public string Files { get; }
    public string Outside { get; }

    public CleanupFixture()
    {
        Files = Directory.CreateDirectory(Path.Combine(Root, "files")).FullName;
        Outside = Directory.CreateDirectory(Path.Combine(Root, "outside")).FullName;
    }

    public string Extended(string name) => @"\\?\" + Path.Combine(Files, name);

    public void WriteOld(string name, DateTimeOffset now) => WriteOldAbsolute(Path.Combine(Files, name), now);

    public void WriteOldAbsolute(string path, DateTimeOffset now)
    {
        Directory.CreateDirectory(@"\\?\" + Path.GetDirectoryName(path)!);
        using var handle = CreateFile(@"\\?\" + path, 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        long timestamp = now.UtcDateTime.AddHours(-2).ToFileTimeUtc();
        if (!SetFileTime(handle, in timestamp, IntPtr.Zero, in timestamp))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public bool TryJunction(string name, string destination)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "/d", "/c", "mklink", "/J", Path.Combine(Files, name), destination },
        })!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(10_000))
        {
            process.Kill();
            Console.WriteLine("Cleanup fixture: mklink timed out.");
            return false;
        }
        string[] outputParts;
        try { outputParts = Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(); }
        catch (TimeoutException)
        {
            Console.WriteLine("Cleanup fixture: mklink output timed out.");
            return false;
        }
        string output = string.Concat(outputParts);
        if (process.ExitCode == 0)
        {
            directory.RememberJunction(Path.Combine(Files, name));
            return true;
        }
        if (output.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Cleanup fixture: Windows denied junction creation.");
            return false;
        }
        throw new InvalidOperationException($"Cannot create QA junction (exit {process.ExitCode}). {output.Trim()}");
    }

    public IDisposable LockSubdirectory(string name)
    {
        var handle = CreateFile(Extended(name), 0x00000001, 0, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    }

    public void MarkPassed() => directory.MarkPassed();
    public void Dispose() => directory.Dispose();

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
        string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileTime(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        in long creation, IntPtr access, in long write);
}
