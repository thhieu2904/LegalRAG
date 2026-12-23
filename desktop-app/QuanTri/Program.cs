namespace HccLongPhu;

/// <summary>Defaults fit the installed layout: HeThong\HccQuanTri.exe with Web\ beside it and DuLieu\ one level up.</summary>
internal sealed record AdminOptions(string Web, string Data, string LocalDirectory, int? DebugPort, TimeSpan LockAfter)
{
    public static AdminOptions Parse(string[] args)
    {
        var home = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var options = new AdminOptions(Path.Combine(AppContext.BaseDirectory, "Web"), Path.Combine(home, "DuLieu"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HccLongPhu"), null, TimeSpan.FromMinutes(10));
        if (args.Length == 0) return options;
        // Tests run against their own folders, never the installed ones.
        if (args.Length % 2 == 0 || args[0] != "--qa" || !args.Contains("--local-dir")) throw new ArgumentException("Tham số mở ứng dụng không hợp lệ.");
        for (var i = 1; i < args.Length; i += 2)
            options = args[i] switch
            {
                "--web" => options with { Web = Path.GetFullPath(args[i + 1]) },
                "--data" => options with { Data = Path.GetFullPath(args[i + 1]) },
                "--local-dir" => options with { LocalDirectory = Path.GetFullPath(args[i + 1]) },
                "--debug-port" => options with { DebugPort = int.Parse(args[i + 1]) },
                "--lock-seconds" => options with { LockAfter = TimeSpan.FromSeconds(int.Parse(args[i + 1])) },
                _ => throw new ArgumentException("Tham số mở ứng dụng không hợp lệ."),
            };
        return options;
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--dat-mat-khau", var file]) return SetFirstPassword(file, AdminOptions.Parse([]).LocalDirectory);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            var options = AdminOptions.Parse(args);
            // One writer at a time; the store relies on it.
            using var single = new Mutex(true, @"Local\HccQuanTri" + (args.Length == 0 ? "" : ".Qa"), out var first);
            if (!first)
            {
                MessageBox.Show("App quản trị đang mở sẵn.", AdminForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            var store = new LocalStore(new DataFolder(options.Data, options.LocalDirectory), options.LocalDirectory);
            var gate = new AdminGate();
            var server = Task.Run(() => LocalServer.StartAsync(store, options.Web, firstPort: 38180, gate)).GetAwaiter().GetResult();
            Application.Run(new AdminForm(options, store, gate, server.Origin));
            Task.Run(() => server.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(4));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or FormatException)
        {
            MessageBox.Show("Không mở được app quản trị. Hãy kiểm tra gói cài đặt.", AdminForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return 0;
    }

    /// <summary>For the installer, which passes the password in a private file. Never replaces a password already set.</summary>
    private static int SetFirstPassword(string file, string localDirectory)
    {
        try
        {
            var password = new AdminPassword(Path.Combine(AppContext.BaseDirectory, "mat-khau-goc.json"), localDirectory);
            if (password.HasOwn) return 2;
            password.Set(File.ReadAllText(file).TrimEnd('\r', '\n'));
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return 1; }
    }
}
