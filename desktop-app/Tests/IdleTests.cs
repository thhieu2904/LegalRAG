using HccLongPhu;

internal static class IdleTests
{
    public static void Run(Action<bool, string> check)
    {
        var settings = new IdleSettings(true, 2, 20);
        var monitor = new IdleMonitor();
        var t = TimeSpan.Zero;
        TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

        check(monitor.Update(S(119), 1, t, settings) == IdleAction.None, "Idle: no prompt before the admin's minutes");
        check(monitor.Update(S(120), 1, t, settings, blocked: true) == IdleAction.None, "Idle: no prompt while a modal dialog is open");
        check(monitor.Update(S(120), 1, t, settings) == IdleAction.Ask, "Idle: prompt after the admin's minutes");
        check(monitor.SecondsLeft(t + S(0.5), settings) == 20, "Idle: countdown starts at ask seconds");
        check(monitor.Update(S(130), 1, t + S(10), settings) == IdleAction.None, "Idle: prompt waits for the countdown");
        check(monitor.Update(S(0), 2, t + S(11), settings) == IdleAction.CancelAsk, "Idle: a touch during the prompt keeps the session");
        check(monitor.State == IdleState.Active, "Idle: back to active after touch");

        check(monitor.Update(S(120), 2, t, settings) == IdleAction.Ask, "Idle: prompt again later");
        check(monitor.Update(S(139), 2, t + S(19.9), settings) == IdleAction.None, "Idle: no wipe before countdown ends");
        check(monitor.Update(S(140), 2, t + S(20), settings) == IdleAction.ShowIdle, "Idle: countdown end shows idle screen");
        check(monitor.Update(S(600), 2, t + S(500), settings) == IdleAction.None, "Idle: idle screen stays without input");
        check(monitor.Update(S(0), 3, t + S(501), settings) == IdleAction.ExitIdle, "Idle: one touch exits the idle screen");
        check(monitor.State == IdleState.Active, "Idle: exit returns to active");

        var off = settings with { Enabled = false };
        check(new IdleMonitor().Update(S(9999), 1, t, off) == IdleAction.None, "Idle: disabled by admin never prompts");
        var asking = new IdleMonitor();
        asking.Update(S(120), 1, t, settings);
        check(asking.Update(S(125), 1, t + S(5), off) == IdleAction.CancelAsk, "Idle: turning off cancels an open prompt");

        check(IdleSettings.Parse("""{"version":3,"config":{"enabled":true,"idle_minutes":5,"ask_seconds":30,"slides":[]}}""")
            == new IdleSettings(true, 5, 30), "Idle: parses admin-service config");
        check(IdleSettings.Parse("""{"config":{"enabled":false,"idle_minutes":999,"ask_seconds":1}}""")
            == new IdleSettings(false, 120, 10), "Idle: clamps out-of-range values");
        foreach (var bad in new[] { "", "null", "[]", """{"config":{}}""", """{"config":{"enabled":"yes","idle_minutes":2,"ask_seconds":20}}""",
            """{"config":{"enabled":true,"idle_minutes":2.5,"ask_seconds":20}}""",
            """{"config":{"enabled":true,"idle_minutes":"2","ask_seconds":20}}""" })
            check(IdleSettings.Parse(bad) is null, "Idle: rejects config " + (bad.Length > 24 ? bad[..24] : bad));
    }
}

internal static class IdleSourceTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(answer(request));
        }
    }

    public static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "hcc-idle-test-" + Guid.NewGuid().ToString("N"));
        var cache = Path.Combine(directory, "idle-settings.json");
        try
        {
            string? path = null;
            var body = """{"version":1,"config":{"enabled":true,"idle_minutes":7,"ask_seconds":25}}""";
            var ok = new Stub(request =>
            {
                path = request.RequestUri!.AbsolutePath;
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };
            });
            using (var source = new IdleSettingsSource(new Uri("http://localhost:8001/"), cache, ok))
            {
                check(source.Current == IdleSettings.Default, "Idle source: defaults before the first answer");
                check(source.RefreshAsync().GetAwaiter().GetResult(), "Idle source: reads admin-service");
                check(path == "/idle-screen/config", "Idle source: public config path");
                check(source.Current == new IdleSettings(true, 7, 25), "Idle source: applies admin minutes");
            }
            var down = new Stub(_ => throw new HttpRequestException("down"));
            using (var source = new IdleSettingsSource(new Uri("http://localhost:8001/"), cache, down))
            {
                check(source.Current == new IdleSettings(true, 7, 25), "Idle source: restart without server keeps last config");
                check(!source.RefreshAsync().GetAwaiter().GetResult(), "Idle source: server down is not an error");
                check(source.Current == new IdleSettings(true, 7, 25), "Idle source: keeps last config while down");
            }
            var broken = new Stub(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("<html>") });
            using (var source = new IdleSettingsSource(new Uri("http://localhost:8001/"), cache, broken))
                check(!source.RefreshAsync().GetAwaiter().GetResult() && source.Current.IdleMinutes == 7, "Idle source: ignores a bad answer");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
    }
}
