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
            Application.Run(new MainForm(config, options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.Text.Json.JsonException)
        {
            MessageBox.Show("Không đọc được cấu hình ứng dụng. Hãy kiểm tra gói cài đặt hoặc liên hệ người phụ trách.",
                MainForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
