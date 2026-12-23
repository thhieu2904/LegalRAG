using Microsoft.Web.WebView2.Core;

namespace HccLongPhu;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--interactive-shortcut-test")
        {
            try
            {
                Directory.CreateDirectory(args[1]);
                File.WriteAllText(Path.Combine(args[1],"coordinator-entry.json"),System.Text.Json.JsonSerializer.Serialize(new{
                    processId=Environment.ProcessId,sessionId=System.Diagnostics.Process.GetCurrentProcess().SessionId,
                    argsCount=args.Length,user=System.Security.Principal.WindowsIdentity.GetCurrent().Name}));
            }
            catch { }
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 2 && args[0] == "--interactive-shortcut-test")
            {
                Application.Run(new ShortcutTestLauncher(Path.GetFullPath(args[1])));
                return;
            }
            var options = LaunchOptions.Parse(args);
            var config = AppConfig.Load(options.ConfigPath);
            var cleanupOptions = config.DataDirectory is null ? options.CreateCleanupOptions(config) : null;
            LocalServer? server = null;
            // The uninstaller looks for this name to ask for the app to be closed first.
            using var running = config.DataDirectory is null ? null : new Mutex(false, @"Local\HccLongPhu.DangChay");
            if (config.DataDirectory is not null)
            {
                var system = Path.GetDirectoryName(options.ConfigPath)!;
                if (File.Exists(Path.Combine(system, "WebView2Loader.dll"))) CoreWebView2Environment.SetLoaderDllFolderPath(system);
                var folder = new DataFolder(Path.Combine(AppContext.BaseDirectory, config.DataDirectory), options.LocalDirectory);
                server = Task.Run(() => LocalServer.StartAsync(new LocalStore(folder, options.LocalDirectory),
                    Path.Combine(system, "Web"), firstPort: 38080)).GetAwaiter().GetResult();
                config = config.WithLocalServer(server.Origin);
            }
            using var cleanup = cleanupOptions is null ? null : new CleanupAgent(cleanupOptions);
            Application.Run(new MainForm(config, options, cleanup));
            if (server is not null) Task.Run(() => server.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(4));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
            or System.Text.Json.JsonException)
        {
            MessageBox.Show("Không đọc được cấu hình ứng dụng. Hãy kiểm tra gói cài đặt hoặc liên hệ người phụ trách.",
                MainForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
