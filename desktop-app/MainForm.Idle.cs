using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HccLongPhu;

// Idle screen: after the admin's minutes without touch/mouse/keyboard the app asks
// "Bạn còn đang sử dụng?", then wipes the citizen's session in all tabs and covers the
// window with the frontend route /man-cho. One touch anywhere returns to the first tab.
internal sealed partial class MainForm
{
    private const string IdleEnvironment = "idle";
    private const string VoiceKey = "voiceSettings";
    private readonly IdleMonitor idleMonitor = new();
    private readonly Stopwatch idleClock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer idleTimer = new() { Interval = 500 };
    private readonly Dictionary<string, Task> firstUseWipes = new();
    private IdleSettingsSource? idleSource;
    private Panel? askCard;
    private Label? askCountdown;
    private Panel? idleCover;
    private WebView2? idleView;
    private bool idleBusy;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    // Same clock as GetLastInputInfo. Environment.TickCount skips sleep time on .NET 11 and later.
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);

    /// <summary>Voice choice kept across wipes. Not personal data; everything else is cleared.</summary>
    public string? SavedVoiceSettings { get; private set; }
    private string VoiceFile => Path.Combine(options.DataDirectory, "voice-settings.json");
    private Uri IdlePageUrl => new(Config.ChatOrigin, "/man-cho");

    private void InitializeIdle()
    {
        SavedVoiceSettings = ReadVoiceFile();
        // QA uses its own profile and opts in to session resets explicitly.
        if ((options.Qa && !options.QaIdle) || CleanupOptions.ParseApi(Config.AdminApiUrl) is not { } api) return;
        idleSource = new IdleSettingsSource(api, Path.Combine(options.DataDirectory, "idle-settings.json"),
            pollInterval: Config.DataDirectory is null ? null : TimeSpan.FromSeconds(5));
        idleTimer.Tick += async (_, _) => await IdleTickAsync();
    }

    private void StartIdle()
    {
        if (idleSource is null) return;
        idleSource.Start();
        idleTimer.Start();
    }

    private static (TimeSpan since, uint stamp) LastInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return (TimeSpan.Zero, 0);
        // Both counters wrap after 49.7 days; unsigned subtraction handles it.
        return (TimeSpan.FromMilliseconds((double)unchecked(GetTickCount() - info.Time)), info.Time);
    }

    private async Task IdleTickAsync()
    {
        if (idleBusy || IsDisposed || !IsHandleCreated || idleSource is null) return;
        idleBusy = true;
        try
        {
            var settings = idleSource.Current;
            var videoTime = settings.Enabled && SelectedGuideBrowser() is { } guide ? await ReadGuideTimeAsync(guide) : null;
            if (IsDisposed || !IsHandleCreated) return;
            var (since, stamp) = LastInput();
            var blocked = !IsWindowEnabled(Handle) || WindowState == FormWindowState.Minimized;
            switch (idleMonitor.Update(since, stamp, idleClock.Elapsed, settings, blocked, videoTime))
            {
                case IdleAction.Ask: ShowAsk(); break;
                case IdleAction.CancelAsk: HideAsk(); break;
                case IdleAction.ShowIdle:
                    HideAsk();
                    await EnterIdleAsync();
                    break;
                case IdleAction.ExitIdle: ExitIdle(); break;
            }
            if (idleMonitor.State == IdleState.Asking && askCountdown is not null)
            {
                var left = idleMonitor.SecondsLeft(idleClock.Elapsed, settings);
                askCountdown.Text = $"Sau {left} giây, màn hình trở về màn chờ và thông tin bạn đã nhập sẽ được xóa.";
            }
        }
        finally { idleBusy = false; }
    }

    // ---- "Bạn còn đang sử dụng?" ----

    private void ShowAsk()
    {
        if (askCard is null)
        {
            var scale = DeviceDpi / 96f;
            askCard = new Panel { BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding((int)(32 * scale)) };
            var title = new Label { Text = "Bạn còn đang sử dụng?", Dock = DockStyle.Top, Height = (int)(64 * scale),
                Font = new Font("Segoe UI", 24f, FontStyle.Bold), ForeColor = Accent, TextAlign = ContentAlignment.MiddleCenter };
            askCountdown = new Label { Dock = DockStyle.Top, Height = (int)(84 * scale), Font = new Font("Segoe UI", 14f),
                ForeColor = Color.FromArgb(65, 58, 53), TextAlign = ContentAlignment.MiddleCenter };
            var stay = new SoftButton { Text = "Tôi vẫn đang dùng", Selected = true, Dock = DockStyle.Bottom, Height = (int)(72 * scale),
                BackColor = Accent, ForeColor = Color.White, Font = new Font("Segoe UI", 16f, FontStyle.Bold) };
            // The tap itself is input, which already cancels the prompt; the click only hides it at once.
            stay.Click += (_, _) => HideAsk();
            askCard.Controls.Add(askCountdown);
            askCard.Controls.Add(title);
            askCard.Controls.Add(stay);
            Controls.Add(askCard);
            Resize += (_, _) => PlaceAsk();
        }
        PlaceAsk();
        askCard.Visible = true;
        askCard.BringToFront();
    }

    private void PlaceAsk()
    {
        if (askCard is null) return;
        var scale = DeviceDpi / 96f;
        var size = new Size(Math.Min(ClientSize.Width - 40, (int)(680 * scale)), (int)(300 * scale));
        askCard.Bounds = new Rectangle((ClientSize.Width - size.Width) / 2, (ClientSize.Height - size.Height) / 2, size.Width, size.Height);
    }

    private void HideAsk()
    {
        if (askCard is not null) askCard.Visible = false;
    }

    // ---- Wipe and idle cover ----

    private async Task EnterIdleAsync()
    {
        try
        {
            if (SelectedGuideBrowser() is { } guide) await LeaveGuideVideoAsync(guide, pause: true);
            SetGuideFullscreen(false);
            await WipeSessionAsync();
            await ShowIdleCoverAsync();
            // Load the first tab behind the cover so one touch shows it at once.
            await SelectTabAsync(0);
            idleCover?.BringToFront();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Trace.WriteLine($"Idle screen failed: {error.GetType().Name}");
        }
    }

    /// <summary>
    /// Logs out of Cổng DVC and drops forms, scanned CCCD and chat history: clears every
    /// profile in use (cookies, storage, cache) and disposes every tab and popup, so nothing
    /// stays in memory. Tabs are recreated fresh on demand. The assistant profile keeps its
    /// sign-in, see <see cref="ProfileWipe"/>.
    /// </summary>
    private async Task WipeSessionAsync()
    {
        await SaveVoiceSettingsAsync();
        foreach (var popup in popups.ToArray()) popup.Close();
        var cleared = new HashSet<string>();
        foreach (var pane in panes)
        {
            if (pane?.View?.CoreWebView2 is not { } core || !cleared.Add(pane.EnvironmentKey)) continue;
            await WipeProfileAsync(pane.EnvironmentKey, core);
        }
        for (var i = 0; i < panes.Length; i++)
        {
            if (panes[i] is not { } pane) continue;
            panes[i] = null;
            content.Controls.Remove(pane);
            pane.View?.Dispose();
            pane.Dispose();
        }
        selected = -1;
    }

    /// <summary>Clears a profile left by an earlier run (crash, power cut) before its first page loads.</summary>
    public Task WipeOnFirstUseAsync(string environmentKey, CoreWebView2 core)
    {
        if (idleSource is null) return Task.CompletedTask;
        if (!firstUseWipes.TryGetValue(environmentKey, out var task))
        {
            task = WipeProfileAsync(environmentKey, core);
            firstUseWipes[environmentKey] = task;
        }
        return task;
    }

    private async Task WipeProfileAsync(string environmentKey, CoreWebView2 core)
    {
        try
        {
            if (!ProfileWipe.KeepsSignIn(environmentKey))
            {
                await core.Profile.ClearBrowsingDataAsync();
                return;
            }
            // Popups from this tab (source documents, Google sign-in) share the profile.
            foreach (var cookie in await core.CookieManager.GetCookiesAsync(""))
                if (!ProfileWipe.KeepsCookie(cookie.Domain, Config)) core.CookieManager.DeleteCookie(cookie);
            await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory
                | CoreWebView2BrowsingDataKinds.DownloadHistory | CoreWebView2BrowsingDataKinds.GeneralAutofill);
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        { Trace.WriteLine($"Clearing {environmentKey} failed: {error.GetType().Name}"); }
    }

    private async Task SaveVoiceSettingsAsync()
    {
        if (panes[2]?.View?.CoreWebView2 is not { } chat ||
            !Uri.TryCreate(chat.Source, UriKind.Absolute, out var source) || !NavigationPolicy.SameOrigin(source, Config.ChatOrigin))
            return;
        try
        {
            var result = await chat.ExecuteScriptAsync($"localStorage.getItem('{VoiceKey}')");
            if (JsonSerializer.Deserialize<string?>(result) is { } value && ValidVoice(value))
            {
                SavedVoiceSettings = value;
                Directory.CreateDirectory(options.DataDirectory);
                File.WriteAllText(VoiceFile, value);
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or JsonException or IOException or UnauthorizedAccessException)
        { }
    }

    private string? ReadVoiceFile()
    {
        try
        {
            if (!File.Exists(VoiceFile)) return null;
            var value = File.ReadAllText(VoiceFile);
            return ValidVoice(value) ? value : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool ValidVoice(string value)
    {
        if (value.Length > 4096) return false;
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException) { return false; }
    }

    private async Task ShowIdleCoverAsync()
    {
        if (idleCover is null)
        {
            idleCover = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(247, 248, 250) };
            idleView = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(247, 248, 250) };
            idleCover.Controls.Add(idleView);
            Controls.Add(idleCover);
            idleCover.BringToFront();
            await idleView.EnsureCoreWebView2Async(await GetEnvironmentAsync(IdleEnvironment));
            var core = idleView.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            // The idle page only shows /man-cho; it never navigates or opens windows.
            core.NavigationStarting += (_, e) =>
            {
                if (e.Uri != "about:blank" && !(Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && NavigationPolicy.SameOrigin(uri, Config.ChatOrigin)))
                    e.Cancel = true;
            };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
            core.DownloadStarting += (_, e) => e.Cancel = true;
        }
        idleCover.Visible = true;
        idleCover.BringToFront();
        // Reload each time so the admin's latest slides apply.
        idleView!.CoreWebView2.Navigate(IdlePageUrl.AbsoluteUri);
    }

    private void ExitIdle()
    {
        if (idleCover is null) return;
        idleCover.Visible = false;
        // Stop videos and timers while hidden.
        idleView?.CoreWebView2?.Navigate("about:blank");
        if (selected != 0 || panes[0] is null) _ = SelectTabAsync(0);
        Activate();
    }

    private void DisposeIdle()
    {
        idleTimer.Stop();
        idleTimer.Dispose();
        idleSource?.Dispose();
        idleView?.Dispose();
    }
}
