using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace HccLongPhu;

internal sealed partial class MainForm
{
    private bool guideFullscreen;
    private FormBorderStyle guidePreviousBorder;
    private FormWindowState guidePreviousState;
    private Rectangle guidePreviousBounds;
    private Task<string>? guideProbe;

    private CoreWebView2? SelectedGuideBrowser() =>
        selected == GuideVideosTab && panes[GuideVideosTab]?.View?.CoreWebView2 is { } core
        && NavigationPolicy.IsChatPage(core.Source, NavigationPolicy.GuideVideosPath, Config) ? core : null;

    private string GuideScript(string body)
    {
        var origin = JsonSerializer.Serialize(Config.ChatOrigin.GetLeftPart(UriPartial.Authority));
        var path = JsonSerializer.Serialize(NavigationPolicy.GuideVideosPath);
        return $"(() => {{ if (location.origin !== {origin} || location.pathname !== {path}) return null; {body} }})()";
    }

    private async Task<double?> ReadGuideTimeAsync(CoreWebView2 core)
    {
        if (guideProbe is { IsCompleted: false }) return null;
        try
        {
            guideProbe = core.ExecuteScriptAsync(GuideScript("""
                const video = document.querySelector('video[data-guide-video]');
                return video && !document.hidden && !video.paused && !video.ended && !video.seeking
                    ? video.currentTime : null;
                """));
            var result = await guideProbe.WaitAsync(TimeSpan.FromMilliseconds(400));
            return ReferenceEquals(SelectedGuideBrowser(), core) ? JsonSerializer.Deserialize<double?>(result) : null;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or JsonException or TimeoutException)
        {
            return null;
        }
    }

    private async Task LeaveGuideVideoAsync(CoreWebView2 core, bool pause)
    {
        try
        {
            var pauseScript = pause ? "document.querySelector('video[data-guide-video]')?.pause();" : "";
            var script = GuideScript(pauseScript + "if (document.fullscreenElement) document.exitFullscreen().catch(() => {});");
            await core.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromMilliseconds(400));
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or TimeoutException) { }
    }

    public void ConfigureGuideFullscreen(CoreWebView2 core)
    {
        core.ContainsFullScreenElementChanged += (_, _) =>
        {
            if (selected == GuideVideosTab && ReferenceEquals(panes[GuideVideosTab]?.View?.CoreWebView2, core))
                SetGuideFullscreen(core.ContainsFullScreenElement && ReferenceEquals(SelectedGuideBrowser(), core));
        };
        core.ProcessFailed += (_, _) =>
        {
            if (selected == GuideVideosTab) SetGuideFullscreen(false);
        };
    }

    private void SetGuideFullscreen(bool fullscreen)
    {
        if (guideFullscreen == fullscreen || IsDisposed) return;
        guideFullscreen = fullscreen;
        if (fullscreen)
        {
            guidePreviousBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            guidePreviousState = WindowState;
            guidePreviousBorder = FormBorderStyle;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromRectangle(guidePreviousBounds).Bounds;
        }
        else
        {
            FormBorderStyle = guidePreviousBorder;
            Bounds = guidePreviousBounds;
            WindowState = guidePreviousState;
        }
        ApplyChrome(fullscreen);
        UpdateToolbar();
    }

    // Row heights are absolute pixels, so they follow the screen's scaling here.
    private void ApplyChrome(bool fullscreen)
    {
        var scale = DeviceDpi / 96f;
        layout.RowStyles[0].Height = fullscreen ? 0 : 94 * scale;
        layout.RowStyles[1].Height = fullscreen ? 0 : 46 * scale;
        content.Padding = fullscreen ? Padding.Empty : new Padding((int)(14 * scale), (int)(8 * scale), (int)(14 * scale), (int)(14 * scale));
    }
}
