using System.Text.Json;

namespace HccLongPhu;

/// <summary>Idle-screen timing from admin-service (page "Màn chờ"). Minutes are what the admin types.</summary>
internal sealed record IdleSettings(bool Enabled, int IdleMinutes, int AskSeconds)
{
    public static readonly IdleSettings Off = new(false, 2, 20);

    public TimeSpan IdleAfter => TimeSpan.FromMinutes(IdleMinutes);
    public TimeSpan AskFor => TimeSpan.FromSeconds(AskSeconds);

    /// <summary>Reads GET /idle-screen/config. Returns null for anything unexpected.</summary>
    public static IdleSettings? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("config", out var config) || config.ValueKind != JsonValueKind.Object)
                return null;
            if (!config.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !config.TryGetProperty("idle_minutes", out var minutes) || minutes.ValueKind != JsonValueKind.Number ||
                !minutes.TryGetInt32(out var idleMinutes) ||
                !config.TryGetProperty("ask_seconds", out var seconds) || seconds.ValueKind != JsonValueKind.Number ||
                !seconds.TryGetInt32(out var askSeconds) || idleMinutes is < 1 or > 120 || askSeconds is < 10 or > 120)
                return null;
            return new(enabled.GetBoolean(), idleMinutes, askSeconds);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// What the wipe between citizens removes. Every profile is cleared completely, except the one that
/// opens AssistantUrl: it keeps the owner's sign-in there and loses other sites' cookies.
/// </summary>
internal static class ProfileWipe
{
    public const string Assistant = "misa";

    public static bool KeepsSignIn(string profile) => profile == Assistant;

    /// <summary>True for cookies the assistant's own host receives, including ones set on its parent domain.</summary>
    public static bool KeepsCookie(string cookieDomain, AppConfig config)
    {
        if (config.AssistantUrl is null) return false;
        var host = new Uri(config.AssistantUrl).Host;
        var domain = cookieDomain.TrimStart('.');
        return domain.Length > 0 && (host.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
    }
}

internal enum IdleState { Active, Asking, Idle }

internal enum IdleAction { None, Ask, CancelAsk, ShowIdle, ExitIdle }

/// <summary>
/// Active → (no input for IdleAfter) → Asking "Bạn còn đang sử dụng?" → (no input for AskFor) → Idle.
/// Any input while Asking returns to Active; any input while Idle exits the idle screen.
/// Input is the system's last-input stamp (GetLastInputInfo), so touches in every WebView2 count.
/// </summary>
internal sealed class IdleMonitor
{
    private uint stateInput;
    private TimeSpan askStarted;
    private double? previousVideoTime;
    private bool playingVideo;
    private TimeSpan? videoStoppedAt;

    public IdleState State { get; private set; } = IdleState.Active;

    /// <param name="sinceInput">Time since the last input.</param>
    /// <param name="inputStamp">Opaque stamp of the last input. A new value means new input.</param>
    /// <param name="now">Monotonic clock.</param>
    /// <param name="blocked">A modal window (Save dialog, message) is open: do not start asking.</param>
    public IdleAction Update(TimeSpan sinceInput, uint inputStamp, TimeSpan now, IdleSettings settings, bool blocked = false, double? videoTime = null)
    {
        if (State != IdleState.Idle)
        {
            var advancing = videoTime is { } current && double.IsFinite(current) && current >= 0
                && previousVideoTime is { } previous && current != previous;
            previousVideoTime = videoTime is { } sample && double.IsFinite(sample) && sample >= 0 ? sample : null;
            if (playingVideo && !advancing) videoStoppedAt = now;
            playingVideo = advancing;
            if (videoStoppedAt is { } stopped && now - stopped < sinceInput) sinceInput = now - stopped;
        }
        switch (State)
        {
            case IdleState.Active:
                if (!settings.Enabled || blocked || playingVideo || sinceInput < settings.IdleAfter) return IdleAction.None;
                State = IdleState.Asking;
                stateInput = inputStamp;
                askStarted = now;
                return IdleAction.Ask;
            case IdleState.Asking:
                if (inputStamp != stateInput || !settings.Enabled || playingVideo)
                {
                    State = IdleState.Active;
                    return IdleAction.CancelAsk;
                }
                if (now - askStarted < settings.AskFor) return IdleAction.None;
                State = IdleState.Idle;
                return IdleAction.ShowIdle;
            default:
                if (inputStamp == stateInput) return IdleAction.None;
                State = IdleState.Active;
                return IdleAction.ExitIdle;
        }
    }

    public int SecondsLeft(TimeSpan now, IdleSettings settings) =>
        State == IdleState.Asking ? Math.Max(0, (int)Math.Ceiling((settings.AskFor - (now - askStarted)).TotalSeconds)) : 0;
}
