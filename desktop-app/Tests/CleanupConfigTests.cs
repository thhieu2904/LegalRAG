using System.Text.Json;
using HccLongPhu;

internal static class CleanupConfigTests
{
    internal static void Run(Action<bool, string> check, AppConfig previous)
    {
        using var directory = new CleanupTestDirectory("cleanup-config-");
        string root = directory.PathOnDisk;
        string configPath = Path.Combine(root, "appsettings.json");
        var data = new Dictionary<string, object?>
        {
            ["PortalUrl"] = previous.PortalUrl,
            ["PublicServicesUrl"] = previous.PublicServicesUrl,
            ["ChatUrl"] = previous.ChatUrl,
            ["ChatHealthUrl"] = previous.ChatHealthUrl,
            ["DossierLookupUrl"] = previous.DossierLookupUrl,
        };
        File.WriteAllText(configPath, JsonSerializer.Serialize(data));
        var old = AppConfig.Load(configPath);
        check(old == previous && old.CleanupApi is null, "Cleanup accepts existing five-field app config");

        foreach (object? url in new object?[] { null, "", "https://example.org", "http://192.168.1.1:8001",
                     "http://a@localhost", "nonsense", "http://localhost/a", "http://localhost/?q=1",
                     "http://localhost/#fragment", "ftp://localhost/", 19001, new { Port = 19001 } })
        {
            data["AdminApiUrl"] = url;
            File.WriteAllText(configPath, JsonSerializer.Serialize(data));
            check(AppConfig.Load(configPath).CleanupApi is null, "Cleanup disables invalid admin URL");
        }
        foreach (string url in new[] { "http://localhost:8001", "http://127.0.0.1:8001/", "http://[::1]:8001" })
            check((previous with { AdminApiUrl = url }).CleanupApi is not null, $"Cleanup accepts local URL {url}");

        var config = previous with { AdminApiUrl = "http://localhost:19001" };
        var normal = LaunchOptions.Parse([]);
        string fakeIdentityFile = Path.Combine(root, "cleanup-agent.json");
        check(normal.CreateCleanupOptions(config, root, root) is null, "Cleanup disables missing identity file");
        foreach (string invalidJson in new[] { "{", "null", "{}", "{\"Key\":123}", "{\"Key\":\"\"}",
                     JsonSerializer.Serialize(new { Key = new string('x', 513) }),
                     JsonSerializer.Serialize(new { Key = "\u1ec5" }), JsonSerializer.Serialize(new { Key = "\t" }) })
        {
            File.WriteAllText(fakeIdentityFile, invalidJson);
            check(normal.CreateCleanupOptions(config, root, root) is null, "Cleanup disables invalid identity file");
        }
        foreach (int length in new[] { 1, 512 })
        {
            File.WriteAllText(fakeIdentityFile, JsonSerializer.Serialize(new { Key = new string('x', length) }));
            var options = normal.CreateCleanupOptions(config, root, root);
            check(options?.Key.Length == length && options.StateDirectory == Path.Combine(root, "HccLongPhu", "Cleanup") &&
                  options.RequiredParent is null, $"Cleanup accepts synthetic identity of length {length}");
        }
        check(LaunchOptions.Parse(["--qa", "--data-dir", root]).CreateCleanupOptions(config, root, root) is null,
            "Cleanup is off in ordinary QA even with a normal identity file");
        var qa = LaunchOptions.Parse(["--qa", "--data-dir", root, "--qa-cleanup", root]);
        var qaOptions = qa.CreateCleanupOptions(config, "unused", "unused");
        check(qaOptions?.StateDirectory == Path.Combine(root, "state") && qaOptions.RequiredParent == Path.Combine(root, "files"),
            "Cleanup QA isolates identity, state and file scope");
        bool failed = false;
        try { LaunchOptions.Parse(["--qa-cleanup", root]); }
        catch (ArgumentException) { failed = true; }
        check(failed, "Cleanup disallows QA cleanup flag in a normal launch");
        directory.MarkPassed();
    }
}
