namespace HccLongPhu;

/// <summary>
/// Pulls the idle-screen timing from admin-service (public GET /idle-screen/config over loopback)
/// once a minute, and keeps the last good answer on disk so a restart without the server still works.
/// </summary>
internal sealed class IdleSettingsSource : IDisposable
{
    private readonly TimeSpan pollInterval;
    private readonly HttpClient http;
    private readonly string cacheFile;
    private readonly CancellationTokenSource stopping = new();
    private volatile IdleSettings current;
    private Task? loop;

    public IdleSettingsSource(Uri api, string cacheFile, HttpMessageHandler? handler = null, TimeSpan? pollInterval = null)
    {
        this.pollInterval = pollInterval ?? TimeSpan.FromSeconds(60);
        this.cacheFile = cacheFile;
        http = new HttpClient(handler ?? CleanupAgent.CreateHttpHandler(), disposeHandler: true)
        {
            BaseAddress = api,
            Timeout = TimeSpan.FromSeconds(8),
        };
        current = ReadCache() ?? IdleSettings.Off;
    }

    public IdleSettings Current => current;

    public void Start() => loop ??= Task.Run(async () =>
    {
        while (!stopping.IsCancellationRequested)
        {
            await RefreshAsync(stopping.Token);
            try { await Task.Delay(pollInterval, stopping.Token); }
            catch (OperationCanceledException) { return; }
        }
    });

    /// <summary>True when the server answered with a valid config.</summary>
    public async Task<bool> RefreshAsync(CancellationToken cancel = default)
    {
        try
        {
            using var response = await http.GetAsync("idle-screen/config", cancel);
            if (!response.IsSuccessStatusCode) return false;
            var body = await response.Content.ReadAsStringAsync(cancel);
            if (body.Length > 2 * 1024 * 1024 || IdleSettings.Parse(body) is not { } settings) return false;
            current = settings;
            WriteCache(body);
            return true;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return false;
        }
    }

    private IdleSettings? ReadCache()
    {
        try { return File.Exists(cacheFile) ? IdleSettings.Parse(File.ReadAllText(cacheFile)) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private void WriteCache(string body)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            var temporary = cacheFile + ".tmp";
            File.WriteAllText(temporary, body);
            File.Move(temporary, cacheFile, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        stopping.Cancel();
        try { loop?.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { }
        http.Dispose();
        stopping.Dispose();
    }
}
