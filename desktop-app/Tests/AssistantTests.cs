using System.Text.Json;
using HccLongPhu;

internal static class AssistantTests
{
    private const string Misa = "https://luatvietnammisa.aicongvu.gov.vn/chat";

    internal static void Run(Action<bool, string> check, AppConfig previous)
    {
        var path = Path.Combine(Path.GetTempPath(), "hcc-assistant-test-" + Guid.NewGuid().ToString("N") + ".json");
        AppConfig Load(object? url, bool include = true)
        {
            var data = new Dictionary<string, object?>
            {
                ["PortalUrl"] = previous.PortalUrl,
                ["PublicServicesUrl"] = previous.PublicServicesUrl,
                ["ChatUrl"] = previous.ChatUrl,
                ["ChatHealthUrl"] = previous.ChatHealthUrl,
                ["DossierLookupUrl"] = previous.DossierLookupUrl,
            };
            if (include) data["AssistantUrl"] = url;
            File.WriteAllText(path, JsonSerializer.Serialize(data));
            return AppConfig.Load(path);
        }
        try
        {
            var old = Load(null, include: false);
            check(old == previous && old.AssistantUrl is null, "Assistant: config without AssistantUrl is unchanged");
            check(old.ChatTabUrl == old.DesktopChatUrl && old.ChatTabProfile == "internal", "Assistant: old config keeps the local chat tab");

            var lite = Load(Misa);
            check(lite.ChatTabUrl == Misa && lite.ChatTabProfile == ProfileWipe.Assistant, "Assistant: chat tab opens MISA in its own profile");
            check(lite.ChatOrigin == previous.ChatOrigin, "Assistant: board, videos and idle screen keep the local origin");

            foreach (object bad in new object[] { "", "nonsense", "http://luatvietnammisa.aicongvu.gov.vn/chat", "https://localhost/chat",
                         "https://127.0.0.1/chat", "https://a:b@example.org/chat", "file:///C:/test", 5 })
            {
                var rejected = false;
                try { Load(bad); }
                catch (Exception error) when (error is InvalidDataException or JsonException) { rejected = true; }
                check(rejected, $"Assistant: rejects AssistantUrl '{bad}'");
            }

            var local = previous with { DataDirectory = "DuLieu", AdminApiUrl = null };
            var served = local.WithLocalServer(new Uri("http://localhost:38080/"));
            check(served.ChatOrigin.Port == 38080 && served.CleanupApi?.AbsoluteUri == "http://localhost:38080/" && served.PortalUrl == previous.PortalUrl,
                "Lite: local pages and idle timing come from the app's own server");
            check(LaunchOptions.Parse([]).LocalDirectory.EndsWith("HccLongPhu") && LaunchOptions.Parse(["--data-dir", Path.GetTempPath()]).LocalDirectory == Path.GetFullPath(Path.GetTempPath()),
                "Lite: a custom data folder also isolates the lite files");

            check(ProfileWipe.KeepsSignIn(ProfileWipe.Assistant), "Wipe: MISA profile keeps its sign-in");
            foreach (var profile in new[] { "portal", "dvc", "internal", "idle" })
                check(!ProfileWipe.KeepsSignIn(profile), $"Wipe: profile {profile} is cleared completely");
            foreach (var domain in new[] { "luatvietnammisa.aicongvu.gov.vn", ".luatvietnammisa.aicongvu.gov.vn", ".aicongvu.gov.vn", "LuatVietNamMisa.AICongVu.gov.vn" })
                check(ProfileWipe.KeepsCookie(domain, lite), $"Wipe: keeps MISA cookie {domain}");
            foreach (var domain in new[] { "luatvietnam.vn", ".google.com", "accounts.google.com", "evilaicongvu.gov.vn", "x.luatvietnammisa.aicongvu.gov.vn.example.org", "", "." })
                check(!ProfileWipe.KeepsCookie(domain, lite), $"Wipe: removes other site's cookie '{domain}'");
            check(!ProfileWipe.KeepsCookie("luatvietnammisa.aicongvu.gov.vn", previous), "Wipe: nothing is kept without AssistantUrl");
        }
        finally { File.Delete(path); }
    }
}
