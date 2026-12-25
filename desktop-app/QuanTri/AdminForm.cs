using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HccLongPhu;

/// <summary>
/// The staff app of the lite edition: a password, then the page /quan-tri. It locks after ten
/// minutes without use; the page keeps running behind the lock, so an unsaved draft is not lost.
/// </summary>
internal sealed class AdminForm : Form
{
    public const string AppName = "Quản trị Trung tâm HCC Long Phú";
    private readonly AdminOptions options;
    private readonly LocalStore store;
    private readonly AdminGate gate;
    private readonly Uri home;
    private readonly AdminPassword password;
    private readonly WebView2 web = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(244, 246, 250) };
    private readonly SoftButton changeButton = PasswordPanel.Button("Đổi mật khẩu", selected: false);
    private readonly SoftButton lockButton = PasswordPanel.Button("Khóa", selected: false);
    private readonly PasswordPanel lockPanel = new("Quản trị", "Nhập mật khẩu để tiếp tục.", ["Mật khẩu"], "Mở", "Quên mật khẩu");
    private readonly PasswordPanel recoverPanel = new("Đặt lại mật khẩu", "Dùng mật khẩu gốc được giao kèm khi cài máy.",
        ["Mật khẩu gốc", "Mật khẩu mới (từ 8 ký tự)", "Nhập lại mật khẩu mới"], "Đặt lại", "Quay lại");
    private readonly PasswordPanel changePanel = new("Đổi mật khẩu", "Nếu quên mật khẩu mới, bạn vẫn đặt lại được bằng mật khẩu gốc.",
        ["Mật khẩu hiện tại", "Mật khẩu mới (từ 8 ký tự)", "Nhập lại mật khẩu mới"], "Đổi", "Hủy");
    private readonly Panel folderPanel;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private readonly Stopwatch unused = Stopwatch.StartNew();
    private string? openFolder;
    private bool webReady;
    private bool unsaved;
    private bool checkingPage;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    public AdminForm(AdminOptions options, LocalStore store, AdminGate gate, Uri origin)
    {
        this.options = options;
        this.store = store;
        this.gate = gate;
        home = new Uri(origin, "/quan-tri");
        password = new AdminPassword(Path.Combine(AppContext.BaseDirectory, "mat-khau-goc.json"), options.LocalDirectory);
        gate.OpenFolder = OpenInExplorer;

        // Staff read this out when asking for help; Package-Lite.ps1 sets it.
        Text = $"{AppName} - bản {Assembly.GetExecutingAssembly().GetName().Version}";
        Font = new Font("Segoe UI", 10.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        MinimumSize = new Size(900, 640);
        Size = new Size(1240, 820);
        StartPosition = FormStartPosition.CenterScreen;
        using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("HccLongPhu.Assets.Hcc.ico");
        if (iconStream is not null) Icon = new Icon(iconStream);

        folderPanel = BuildFolderPanel();
        content.Controls.AddRange([web, lockPanel, recoverPanel, changePanel, folderPanel]);
        var bar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Color.White, Padding = new Padding(18, 5, 12, 5) };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        actions.Controls.AddRange([changeButton, lockButton]);
        bar.Controls.Add(new Label { Text = AppName, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = SoftButton.Accent });
        bar.Controls.Add(actions);
        Controls.Add(content);
        Controls.Add(bar);

        lockPanel.Submit = entry =>
        {
            if (!password.PackageReady && !password.HasOwn) return "Gói cài thiếu tệp mật khẩu. Hãy liên hệ người phụ trách.";
            if (!password.Open(entry[0])) return Refused("Mật khẩu chưa đúng.");
            Unlock();
            return null;
        };
        lockPanel.Secondary += () => { lockPanel.Visible = false; recoverPanel.Open(); };
        recoverPanel.Submit = entry => SetPassword(entry, password.Recover, "Mật khẩu gốc chưa đúng.", Unlock);
        recoverPanel.Secondary += LockApp;
        changePanel.Submit = entry => SetPassword(entry, password.Open, "Mật khẩu hiện tại chưa đúng.", ShowContent);
        changePanel.Secondary += ShowContent;
        changeButton.Click += (_, _) => { HidePanels(); changePanel.Open(); };
        lockButton.Click += (_, _) => LockApp();
        timer.Tick += async (_, _) => await TickAsync();
        Shown += (_, _) => { LockApp(); timer.Start(); };
        FormClosing += ConfirmClose;
    }

    private string Refused(string text) => password.SecondsBlocked is > 0 and var seconds ? $"Nhập sai nhiều lần. Thử lại sau {seconds} giây." : text;

    private string? SetPassword(string[] entry, Func<string, bool> check, string wrong, Action done)
    {
        if (AdminPassword.Problem(entry[1]) is { } problem) return problem;
        if (entry[1] != entry[2]) return "Hai lần nhập mật khẩu mới không giống nhau.";
        if (!check(entry[0])) return Refused(wrong);
        try { password.Set(entry[1]); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Chưa lưu được mật khẩu. Hãy thử lại."; }
        done();
        MessageBox.Show(this, "Đã lưu mật khẩu mới.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        return null;
    }

    // ---- Lock ----

    private void HidePanels()
    {
        web.Visible = false;
        foreach (var panel in new Panel[] { lockPanel, recoverPanel, changePanel, folderPanel }) panel.Visible = false;
    }

    private void LockApp()
    {
        gate.Unlocked = false;
        changeButton.Enabled = lockButton.Enabled = false;
        HidePanels();
        lockPanel.Open(unsaved ? "Phần đang sửa vẫn được giữ, mở khóa để lưu." : "");
    }

    private void Unlock()
    {
        gate.Unlocked = true;
        unused.Restart();
        changeButton.Enabled = lockButton.Enabled = true;
        ShowContent();
    }

    private async void ShowContent()
    {
        HidePanels();
        var folder = store.PrepareFirstUse() ? store.Location.Find() : null;
        if (folder is null) { folderPanel.Visible = true; folderPanel.BringToFront(); return; }
        web.Visible = true;
        web.BringToFront();
        try
        {
            if (!webReady) await InitializeWebAsync();
            // Another folder means other content: load the page again.
            if (openFolder != folder) { openFolder = folder; web.CoreWebView2.Navigate(home.AbsoluteUri); }
            web.Focus();
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or WebView2RuntimeNotFoundException or IOException)
        {
            if (!IsDisposed) MessageBox.Show(this, "Không mở được trang quản trị. Kiểm tra Microsoft Edge WebView2 Runtime rồi mở lại app.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task TickAsync()
    {
        if (!gate.Unlocked) return;
        // Input elsewhere (a visitor using the main app) does not keep this app open.
        GetWindowThreadProcessId(GetForegroundWindow(), out var owner);
        var input = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        var recent = GetLastInputInfo(ref input) && unchecked(GetTickCount() - input.Time) < 2000;
        if (gate.Uploading || (recent && owner == (uint)Environment.ProcessId)) unused.Restart();
        if (unused.Elapsed >= options.LockAfter) { LockApp(); return; }

        if (web.Visible && store.Location.Find() is null) { ShowContent(); return; }
        if (!webReady || checkingPage) return;
        checkingPage = true;
        try { unsaved = await web.CoreWebView2.ExecuteScriptAsync("window.hccUnsaved === true") == "true"; }
        catch (Exception error) when (error is COMException or InvalidOperationException) { }
        finally { checkingPage = false; }
    }

    private void ConfirmClose(object? sender, FormClosingEventArgs e)
    {
        if (!unsaved || e.CloseReason != CloseReason.UserClosing) return;
        e.Cancel = MessageBox.Show(this, "Có thay đổi chưa lưu hoặc video đang tải lên. Vẫn đóng và bỏ phần này?", AppName,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
    }

    // ---- Page ----

    private async Task InitializeWebAsync()
    {
        var environmentOptions = new CoreWebView2EnvironmentOptions { Language = "vi" };
        if (options.DebugPort is { } port) environmentOptions.AdditionalBrowserArguments = $"--remote-debugging-port={port}";
        await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, Path.Combine(options.LocalDirectory, "QuanTri"), environmentOptions));
        var core = web.CoreWebView2;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDevToolsEnabled = options.DebugPort is not null;
        core.Settings.IsStatusBarEnabled = false;
        // F5 and Ctrl+R would drop an unsaved draft.
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        var cookie = core.CookieManager.CreateCookie(AdminGate.Cookie, gate.Token, home.Host, "/admin");
        cookie.IsHttpOnly = true;
        cookie.SameSite = CoreWebView2CookieSameSiteKind.Strict;
        core.CookieManager.AddOrUpdateCookie(cookie);
        core.NavigationStarting += (_, e) =>
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) || target.Host != home.Host || target.Port != home.Port) e.Cancel = true;
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
        core.DownloadStarting += SaveDownload;
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited) { unsaved = false; core.Reload(); }
        };
        webReady = true;
    }

    private void SaveDownload(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var deferral = e.GetDeferral();
        e.Handled = true;
        // Leave the WebView event before a modal dialog starts its own message loop.
        BeginInvoke(() =>
        {
            using (deferral)
            {
                using var dialog = new SaveFileDialog { Title = "Lưu ảnh QR", FileName = Path.GetFileName(e.ResultFilePath), Filter = "Ảnh PNG (*.png)|*.png", RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK) e.ResultFilePath = dialog.FileName;
                else e.Cancel = true;
            }
        });
    }

    private static string? OpenInExplorer(string path)
    {
        try
        {
            using var opened = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { return "Windows không cho mở thư mục. Ảnh QR nằm ở: " + path; }
    }

    // ---- Lost data folder ----

    private Panel BuildFolderPanel()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = content.BackColor };
        var card = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White, Padding = new Padding(32, 26, 32, 26) };
        card.Controls.Add(new Label { Text = "Không thấy thư mục dữ liệu", AutoSize = true, Font = new Font("Segoe UI", 18f, FontStyle.Bold), ForeColor = SoftButton.Accent });
        card.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(620, 0), Font = new Font("Segoe UI", 11f), Margin = new Padding(3, 8, 3, 14),
            Text = $"App tìm ở: {store.Location.BesideApp}\n\nThư mục DuLieu chứa thủ tục, mã QR và video. Nếu nó bị chuyển đi, hãy chọn lại chỗ mới. Nếu đã mất hẳn, hãy tạo thư mục mới." });
        var choose = PasswordPanel.Button("Chọn thư mục có sẵn", selected: true);
        var create = PasswordPanel.Button("Tạo thư mục mới", selected: false);
        choose.Click += (_, _) => ChooseFolder();
        create.Click += (_, _) => CreateFolder();
        var actions = new FlowLayoutPanel { AutoSize = true };
        actions.Controls.AddRange([choose, create]);
        card.Controls.Add(actions);
        panel.Controls.Add(card);
        void Centre() => card.Location = new Point(Math.Max(0, (panel.Width - card.Width) / 2), Math.Max(0, (panel.Height - card.Height) / 2));
        panel.Resize += (_, _) => Centre();
        card.SizeChanged += (_, _) => Centre();
        return panel;
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Chọn thư mục DuLieu", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        static bool HasData(string path) => File.Exists(Path.Combine(path, "cau-hinh.json")) || File.Exists(Path.Combine(path, "cau-hinh.du-phong.json"));
        var folder = dialog.SelectedPath;
        if (!HasData(folder) && HasData(Path.Combine(folder, "DuLieu"))) folder = Path.Combine(folder, "DuLieu");
        if (!HasData(folder) && MessageBox.Show(this, "Thư mục này chưa có dữ liệu của app. Vẫn dùng thư mục này?", AppName,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        TryFolder(() => store.Location.Choose(folder));
    }

    private void CreateFolder()
    {
        if (MessageBox.Show(this, $"Tạo thư mục mới, chưa có thủ tục và video đã lưu, tại:\n{store.Location.BesideApp}", AppName,
            MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK)
            TryFolder(() => Directory.CreateDirectory(store.Location.BesideApp));
    }

    private void TryFolder(Action action)
    {
        try { action(); ShowContent(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, "Windows không cho dùng thư mục này. Hãy chọn chỗ khác.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); web.Dispose(); }
        base.Dispose(disposing);
    }
}
