using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HccLongPhu;

internal sealed class BrowserPane : Panel
{
    private readonly MainForm owner;
    private readonly Panel notice;
    private readonly Label noticeText;
    private readonly Button retry;
    private Task? initialization;
    private bool disposed;
    private ulong lastNavigation;
    public string FunctionName { get; }
    public string HomeUrl { get; }
    public string EnvironmentKey { get; }
    public bool InternalPane => EnvironmentKey == "internal";
    public WebView2? View { get; private set; }
    public string Status { get; private set; } = "";
    public bool Failed { get; private set; }

    public BrowserPane(MainForm owner, string name, string url, string environmentKey)
    {
        this.owner = owner;
        FunctionName = name;
        HomeUrl = url;
        EnvironmentKey = environmentKey;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        noticeText = new Label { TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill,
            Text = $"Đang mở {name}…", Font = new Font("Segoe UI", 12), Padding = new Padding(24) };
        retry = new SoftButton { Text = "Thử lại", Width = 120, Height = 38, Selected = true, Visible = false,
            FlatStyle = FlatStyle.Flat, BackColor = MainForm.Accent, ForeColor = Color.White };
        var retryRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 64,
            FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(24, 4, 0, 0) };
        retryRow.Controls.Add(retry);
        notice = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(250, 249, 247) };
        notice.Controls.Add(noticeText);
        notice.Controls.Add(retryRow);
        Controls.Add(notice);
        retry.Click += async (_, _) => await NavigateAsync(HomeUrl);
        SetStatus($"Đang mở {name}…");
    }

    public async Task EnsureInitializedAsync()
    {
        if (View?.CoreWebView2 is not null) return;
        initialization ??= InitializeAsync();
        try { await initialization; }
        catch { initialization = null; throw; }
    }

    private async Task InitializeAsync()
    {
        View?.Dispose();
        View = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.White };
        Controls.Add(View);
        View.BringToFront();
        var environment = await owner.GetEnvironmentAsync(EnvironmentKey);
        if (disposed) return;
        await View.EnsureCoreWebView2Async(environment);
        await owner.WipeOnFirstUseAsync(EnvironmentKey, View.CoreWebView2);
        if (disposed) return;
        View.ZoomFactor = 1.10;
        if (InternalPane)
            await View.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(DesktopModeScript.Build(owner.Config, owner.SavedVoiceSettings));
        owner.ConfigureBrowser(View.CoreWebView2, InternalPane, FunctionName);
        owner.ConfigurePaneShortcuts(View);
        if (InternalPane && NavigationPolicy.IsChatPage(HomeUrl, NavigationPolicy.GuideVideosPath, owner.Config))
            owner.ConfigureGuideFullscreen(View.CoreWebView2);
        View.CoreWebView2.NavigationStarting += (_, args) =>
        {
            if (!NavigationPolicy.CanNavigate(args.Uri, InternalPane, owner.Config))
            {
                args.Cancel = true;
                owner.ShowBlockedNavigation();
                return;
            }
            lastNavigation = args.NavigationId;
            Failed = false;
            notice.Visible = false;
            SetStatus($"Đang tải {FunctionName}…");
        };
        View.CoreWebView2.NavigationCompleted += (_, args) =>
        {
            if (args.NavigationId != lastNavigation || disposed) return;
            var errorName = args.WebErrorStatus.ToString();
            if (!args.IsSuccess && (errorName.Contains("Certificate", StringComparison.Ordinal) ||
                errorName.Contains("Authentication", StringComparison.Ordinal)))
            {
                // Keep the runtime's security/authentication page visible, with no bypass or replacement.
                Failed = true;
                notice.Visible = false;
                SetStatus($"{FunctionName}: cần kiểm tra kết nối hoặc xác thực");
            }
            else if ((!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) || args.HttpStatusCode >= 500)
                ShowFailure($"Chưa kết nối được {FunctionName}. Kiểm tra kết nối rồi bấm Thử lại.");
            else if (args.IsSuccess)
            {
                Failed = false;
                notice.Visible = false;
                SetStatus($"{FunctionName} đã mở");
            }
            owner.RecordQa();
        };
        View.CoreWebView2.HistoryChanged += (_, _) => owner.UpdateToolbar();
        View.CoreWebView2.ProcessFailed += (_, args) =>
        {
            if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                View?.Dispose();
                View = null;
                initialization = null;
                ShowFailure($"{FunctionName} tạm dừng. Bấm Thử lại để mở lại.");
            }
        };
        View.CoreWebView2.SourceChanged += (_, _) => owner.RecordQa();
    }

    public async Task NavigateAsync(string url)
    {
        try
        {
            SetStatus($"Đang mở {FunctionName}…");
            await EnsureInitializedAsync();
            if (!disposed) View!.CoreWebView2.Navigate(url);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowFailure("Máy chưa có thành phần trình duyệt cần thiết. Nhờ người phụ trách cài Microsoft Edge WebView2 Runtime, rồi bấm Thử lại.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!disposed) ShowFailure($"Không mở được {FunctionName}. Bấm Thử lại hoặc liên hệ người phụ trách.");
        }
    }

    public async Task RefreshAsync()
    {
        if (View?.CoreWebView2 is null || Failed) await NavigateAsync(HomeUrl);
        else View.CoreWebView2.Reload();
    }

    private void ShowFailure(string text)
    {
        Failed = true;
        retry.Visible = true;
        noticeText.Text = text;
        notice.Visible = true;
        notice.BringToFront();
        SetStatus($"{FunctionName} chưa kết nối");
    }

    private void SetStatus(string status)
    {
        Status = status;
        owner.UpdateToolbar();
    }

    protected override void Dispose(bool disposing)
    {
        disposed = true;
        base.Dispose(disposing);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width <= 0 || Height <= 0) return;
        using var shape = SoftButton.RoundedShape(new RectangleF(0, 0, Width, Height), 12 * DeviceDpi / 96f);
        var previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
    }
}
