using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HccLongPhu;

internal sealed partial class MainForm : Form
{
    public const string AppName = "Trung tâm HCC Long Phú";
    public static readonly Color Accent = Color.FromArgb(155, 30, 43);
    private static readonly string[] TabNames = ["Văn bản thường gặp", "Cổng Dịch vụ công", "Chat AI", "Tra cứu hồ sơ", "Thủ tục niêm yết", "Video hướng dẫn"];
    private const int ChatTab = 2;
    private const int GuideVideosTab = 5;
    private readonly LaunchOptions options;
    private readonly CleanupAgent? cleanup;
    private readonly Dictionary<string, Task<CoreWebView2Environment>> environments = new();
    private readonly BrowserPane?[] panes = new BrowserPane?[TabNames.Length];
    private readonly Button[] tabs = new Button[TabNames.Length];
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(244, 246, 250), Padding = new Padding(14, 8, 14, 14) };
    private readonly Button back = ToolbarButton("Quay lại");
    private readonly Button home = ToolbarButton("Trang đầu");
    private readonly Button refresh = ToolbarButton("Tải lại");
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight,
        ForeColor = Color.FromArgb(93, 88, 85), AutoEllipsis = true, Padding = new Padding(12, 0, 12, 0) };
    private readonly Label backendMessage = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(16, 0, 4, 0), AutoEllipsis = true };
    private readonly Button backendRetry = ToolbarButton("Thử lại");
    private readonly Panel backendNotice = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(255, 243, 219) };
    private readonly TableLayoutPanel layout;
    private readonly HttpClient healthClient = new() { Timeout = TimeSpan.FromSeconds(4) };
    private readonly System.Windows.Forms.Timer healthTimer = new() { Interval = 20000 };
    private readonly List<Form> popups = [];
    private bool checkingHealth;
    private bool backendAvailable;
    private bool backendChecked;
    private int selected = -1;
    public AppConfig Config { get; }

    public MainForm(AppConfig config, LaunchOptions options, CleanupAgent? cleanup = null)
    {
        Config = config;
        this.options = options;
        this.cleanup = cleanup;
        Text = AppName;
        Font = new Font("Segoe UI", 10.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(900, 640);
        Size = new Size(1200, 800);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        KeyPreview = true;
        using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("HccLongPhu.Assets.Hcc.ico");
        if (iconStream is not null) Icon = new Icon(iconStream);

        layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.White };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tabRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = TabNames.Length, RowCount = 1,
            Padding = new Padding(14, 12, 14, 6), BackColor = Color.FromArgb(244, 246, 250), Margin = Padding.Empty };
        for (var i = 0; i < tabs.Length; i++)
        {
            tabRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / tabs.Length));
            var index = i;
            tabs[i] = new SoftButton { NavigationIcon = i, Text = TabNames[i], AccessibleName = TabNames[i], Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Accent,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), Margin = new Padding(5, 0, 5, 0),
                UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            tabs[i].FlatAppearance.BorderColor = Color.FromArgb(224, 215, 207);
            tabs[i].Click += async (_, _) => await SelectTabAsync(index);
            tabRow.Controls.Add(tabs[i], i, 0);
        }
        var toolbar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 3, 14, 3), Margin = Padding.Empty,
            BackColor = Color.FromArgb(244, 246, 250) };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 330, WrapContents = false };
        actions.Controls.AddRange([back, home, refresh]);
        toolbar.Controls.Add(status);
        toolbar.Controls.Add(actions);
        backendRetry.Dock = DockStyle.Right;
        backendRetry.Width = 110;
        backendNotice.Controls.Add(backendMessage);
        backendNotice.Controls.Add(backendRetry);
        layout.Controls.Add(tabRow, 0, 0);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(backendNotice, 0, 2);
        layout.Controls.Add(content, 0, 3);
        content.Margin = Padding.Empty;
        Controls.Add(layout);
        InitializeIdle();

        back.Click += (_, _) => { if (Current?.View?.CoreWebView2?.CanGoBack == true) Current.View.CoreWebView2.GoBack(); };
        home.Click += async (_, _) => { if (Current is not null) await Current.NavigateAsync(Current.HomeUrl); };
        refresh.Click += async (_, _) => { if (Current is not null) await Current.RefreshAsync(); if (LocalChatSelected) await CheckHealthAsync(); };
        backendRetry.Click += async (_, _) => await CheckHealthAsync();
        healthTimer.Tick += async (_, _) => { if (LocalChatSelected) await CheckHealthAsync(); };
        Shown += async (_, _) =>
        {
            cleanup?.Start();
            ApplyChrome(fullscreen: false);
            WindowState = options.QaWindowSize.HasValue ? FormWindowState.Normal : FormWindowState.Maximized;
            if (options.QaWindowSize is Size qaSize) Size = qaSize;
            await SelectTabAsync(0);
            healthTimer.Start();
            StartIdle();
            RecordQa();
            if (options.ServerCaptureDirectory is not null)
                await RunServerCaptureAsync(options.ServerCaptureDirectory);
            if (options.SuiteDirectory is not null)
                await RunFullSuiteAsync(options.SuiteDirectory);
        };
        Resize += (_, _) => RecordQa();
        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D6)
            { e.Handled = true; await SelectTabAsync(e.KeyCode - Keys.D1); }
        };
    }

    /// <summary>The local Chat AI is on screen. False when AssistantUrl replaces it: there is no local service to check.</summary>
    private bool LocalChatSelected => selected == ChatTab && Config.AssistantUrl is null;
    private BrowserPane? Current => selected >= 0 ? panes[selected] : null;
    private static Button ToolbarButton(string text)
    {
        var button = new SoftButton { Text = text, Width = 100, Height = 34, FlatStyle = FlatStyle.Flat,
            BackColor = Color.White, ForeColor = Color.FromArgb(65, 58, 53), Margin = new Padding(0, 0, 6, 0) };
        button.FlatAppearance.BorderColor = Color.FromArgb(221, 216, 210);
        return button;
    }

    public async Task SelectTabAsync(int index)
    {
        if (IsDisposed || (idleCover?.Visible == true && index != 0)) return;
        if (selected == GuideVideosTab && index != selected)
        {
            var video = SelectedGuideBrowser();
            selected = index;
            SetGuideFullscreen(false);
            if (video is not null) _ = LeaveGuideVideoAsync(video, pause: true);
        }
        selected = index;
        for (var i = 0; i < tabs.Length; i++)
        {
            ((SoftButton)tabs[i]).Selected = i == index;
            tabs[i].BackColor = i == index ? Accent : Color.White;
            tabs[i].ForeColor = i == index ? Color.White : Accent;
            tabs[i].Invalidate();
            if (panes[i] is not null) panes[i]!.Visible = i == index;
        }
        var created = panes[index] is null;
        if (created)
        {
            var urls = new[] { Config.PortalUrl, Config.PublicServicesUrl, Config.ChatTabUrl, Config.DossierLookupUrl,
                new Uri(Config.ChatOrigin, NavigationPolicy.ProcedureBoardPath).AbsoluteUri,
                new Uri(Config.ChatOrigin, NavigationPolicy.GuideVideosPath).AbsoluteUri };
            var environmentKeys = new[] { "portal", "dvc", Config.ChatTabProfile, "dvc", "internal", "internal" };
            var pane = new BrowserPane(this, TabNames[index], urls[index], environmentKeys[index]);
            panes[index] = pane;
            content.Controls.Add(pane);
        }
        panes[index]!.Visible = true;
        panes[index]!.BringToFront();
        UpdateToolbar();
        RecordQa();
        if (LocalChatSelected) _ = CheckHealthAsync();
        if (created) await panes[index]!.NavigateAsync(panes[index]!.HomeUrl);
    }

    public void ConfigurePaneShortcuts(WebView2 view)
    {
        // WebView2 raises KeyDown on the control for Ctrl shortcuts; the form's KeyPreview does not see them.
        view.KeyDown += (_, e) =>
        {
            if (!e.Control || e.Alt || e.KeyCode < Keys.D1 || e.KeyCode > Keys.D6) return;
            e.Handled = true;
            var index = e.KeyCode - Keys.D1;
            BeginInvoke(new Action(() => _ = SelectTabAsync(index)));
        };
    }

    public Task<CoreWebView2Environment> GetEnvironmentAsync(string key)
    {
        if (!environments.TryGetValue(key, out var task) || task.IsFaulted)
        {
            var environmentOptions = new CoreWebView2EnvironmentOptions();
            if (options.Qa && options.DebugPort.HasValue)
            {
                var offset = key switch { "portal" => 1, "dvc" => 2, ProfileWipe.Assistant => 3, _ => 0 };
                environmentOptions.AdditionalBrowserArguments = $"--remote-debugging-port={options.DebugPort.Value + offset}";
            }
            // Idle-screen videos start without a touch, with sound when the admin turns it on.
            if (key == IdleEnvironment)
                environmentOptions.AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required";
            task = CoreWebView2Environment.CreateAsync(null, Path.Combine(options.DataDirectory, key), environmentOptions);
            environments[key] = task;
        }
        return task;
    }

    public void ConfigureBrowser(CoreWebView2 core, bool internalPane, string functionName)
    {
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDevToolsEnabled = options.Qa;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsBuiltInErrorPageEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.FrameNavigationStarting += (_, e) =>
        {
            if (!NavigationPolicy.CanNavigate(e.Uri, internalPane, Config)) e.Cancel = true;
        };
        core.PermissionRequested += (_, e) =>
        {
            // Default runtime prompt only for deliberate camera/mic access from the configured chat origin.
            var trusted = internalPane && Uri.TryCreate(e.Uri, UriKind.Absolute, out var origin)
                && NavigationPolicy.SameOrigin(origin, Config.ChatOrigin);
            if ((e.PermissionKind == CoreWebView2PermissionKind.Camera || e.PermissionKind == CoreWebView2PermissionKind.Microphone)
                && !trusted) e.State = CoreWebView2PermissionState.Deny;
            else e.State = CoreWebView2PermissionState.Default;
            e.SavesInProfile = false;
        };
        core.NewWindowRequested += async (_, e) =>
        {
            using var deferral = e.GetDeferral();
            e.Handled = true;
            try
            {
                var postedProcedure = NavigationPolicy.IsChatPage(core.Source, NavigationPolicy.ProcedureBoardPath, Config);
                if (postedProcedure && !NavigationPolicy.CanOpenPostedProcedure(e.Uri, e.OriginalSourceFrameInfo.Source, Config))
                {
                    ShowBlockedNavigation();
                    return;
                }
                if (postedProcedure || NavigationPolicy.IsProcedure(e.Uri, core.Source, Config))
                {
                    await SelectTabAsync(1);
                    await panes[1]!.NavigateAsync(e.Uri);
                    return;
                }
                if (!NavigationPolicy.CanNavigate(e.Uri, internalPane, Config)) { ShowBlockedNavigation(); return; }
                // Use the opener's environment and never Navigate before assigning NewWindow.
                // WebView2 owns the initial popup navigation and preserves the JS opener/SSO flow.
                var popup = new PopupForm(this, core.Environment, internalPane, functionName);
                popups.Add(popup);
                popup.FormClosed += (_, _) => popups.Remove(popup);
                popup.Show(this);
                await popup.InitializeAsync();
                e.NewWindow = popup.Browser.CoreWebView2;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (!IsDisposed) MessageBox.Show(this, "Không mở được cửa sổ của chức năng này. Hãy thử lại.",
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
        core.WindowCloseRequested += (_, _) =>
        {
            var popup = popups.OfType<PopupForm>().FirstOrDefault(p => p.Browser.CoreWebView2 == core);
            popup?.Close();
        };
        core.NavigationStarting += (_, e) =>
        {
            if (!NavigationPolicy.CanNavigate(e.Uri, internalPane, Config)) { e.Cancel = true; ShowBlockedNavigation(); }
        };
        core.DownloadStarting += (_, e) => HandleDownloadStarting(core, e);
    }

    private async Task CheckHealthAsync()
    {
        if (checkingHealth || IsDisposed) return;
        checkingHealth = true;
        try
        {
            using var response = await healthClient.GetAsync(Config.ChatHealthUrl, HttpCompletionOption.ResponseHeadersRead);
            backendAvailable = response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { backendAvailable = false; }
        catch (TaskCanceledException) { backendAvailable = false; }
        catch (ObjectDisposedException) { return; }
        finally { checkingHealth = false; }
        backendChecked = true;
        if (!IsDisposed) { UpdateToolbar(); RecordQa(); }
    }

    public void UpdateToolbar()
    {
        if (IsDisposed || selected < 0) return;
        status.Text = Current?.Status ?? $"Đang mở {TabNames[selected]}…";
        back.Enabled = Current?.View?.CoreWebView2?.CanGoBack == true;
        var showBackendNotice = !guideFullscreen && LocalChatSelected && backendChecked && !backendAvailable;
        layout.RowStyles[2].Height = showBackendNotice ? 42 * DeviceDpi / 96f : 0;
        backendNotice.Visible = showBackendNotice;
        backendMessage.Text = "Chat AI chưa kết nối. Kiểm tra dịch vụ rồi bấm Thử lại.";
    }

    public void ShowBlockedNavigation()
    {
        if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() =>
            MessageBox.Show(this, "Ứng dụng không mở loại liên kết này. Hãy dùng các chức năng đang có hoặc liên hệ người phụ trách.",
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Information)));
    }

    public void RecordQa()
    {
        if (!options.Qa || IsDisposed || !IsHandleCreated) return;
        try
        {
            Directory.CreateDirectory(options.DataDirectory);
            var snapshot = new
            {
                app = AppName, version = "1.0.0", processId = Environment.ProcessId, dpi = DeviceDpi,
                windowState = WindowState.ToString(), width = Width, height = Height,
                selectedTab = selected >= 0 ? TabNames[selected] : "", backendChecked, backendAvailable,
                tabs = panes.Select((p, i) => new { name = TabNames[i], initialized = p?.View?.CoreWebView2 is not null,
                    runtime = p?.View?.CoreWebView2?.Environment.BrowserVersionString,
                    failed = p?.Failed ?? false, visible = p?.Visible ?? false,
                    bounds = new { x = tabs[i].Left, y = tabs[i].Top, width = tabs[i].Width, height = tabs[i].Height },
                    fontSize = ((SoftButton)tabs[i]).RenderedFontSize, textWidth = ((SoftButton)tabs[i]).RenderedTextWidth,
                    availableTextWidth = ((SoftButton)tabs[i]).AvailableTextWidth,
                    textHeight = ((SoftButton)tabs[i]).RenderedTextHeight, availableTextHeight = ((SoftButton)tabs[i]).AvailableTextHeight }),
            };
            File.WriteAllText(Path.Combine(options.DataDirectory, "qa-state.json"), JsonSerializer.Serialize(snapshot,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cleanup?.Dispose();
            DisposeIdle();
            healthTimer.Stop();
            healthTimer.Dispose();
            healthClient.Dispose();
            foreach (var popup in popups.ToArray()) popup.Close();
        }
        base.Dispose(disposing);
    }
}
