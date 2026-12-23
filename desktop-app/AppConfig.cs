using System.Text.Json;
using System.Text.Json.Serialization;

namespace HccLongPhu;

internal sealed record AppConfig(string PortalUrl, string PublicServicesUrl, string ChatUrl,
    string ChatHealthUrl, string DossierLookupUrl,
    [property: JsonConverter(typeof(OptionalUrlConverter))] string? AdminApiUrl = null,
    string? AssistantUrl = null,
    string? DataDirectory = null)
{
    public static AppConfig Load(string path)
    {
        var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Thiếu cấu hình ứng dụng.");
        // AssistantUrl is optional: without it the chat tab stays on the local Chat AI.
        foreach (var url in new[] { config.PortalUrl, config.PublicServicesUrl, config.DossierLookupUrl, config.AssistantUrl ?? config.PortalUrl })
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.IsLoopback || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("Địa chỉ chức năng công khai không hợp lệ.");
        }
        foreach (var url in new[] { config.ChatUrl, config.ChatHealthUrl })
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsLoopback ||
                (uri.Scheme != "http" && uri.Scheme != "https") || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("Địa chỉ Chat AI nội bộ không hợp lệ.");
        }
        if (config.DataDirectory is not null && string.IsNullOrWhiteSpace(config.DataDirectory))
            throw new InvalidDataException("Thư mục dữ liệu không hợp lệ.");
        return config;
    }

    /// <summary>Lite edition: posted procedures, videos and the idle screen come from the server inside this app.</summary>
    public AppConfig WithLocalServer(Uri origin) => this with
    {
        ChatUrl = new Uri(origin, "/chat").AbsoluteUri,
        ChatHealthUrl = new Uri(origin, "/health").AbsoluteUri,
        AdminApiUrl = origin.AbsoluteUri,
    };

    public string DesktopChatUrl => ChatUrl + (ChatUrl.Contains('?') ? "&" : "?") + "desktop=1";
    public string ChatTabUrl => AssistantUrl ?? DesktopChatUrl;
    public string ChatTabProfile => AssistantUrl is null ? "internal" : ProfileWipe.Assistant;
    public Uri ChatOrigin => new(ChatUrl);
    public Uri? CleanupApi => CleanupOptions.ParseApi(AdminApiUrl);
}

internal sealed class OptionalUrlConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return reader.GetString();
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

internal sealed record LaunchOptions(string ConfigPath, string DataDirectory, bool Qa, int? DebugPort,
    System.Drawing.Size? QaWindowSize, string? ServerCaptureDirectory, string? SuiteDirectory, string? CleanupQaDirectory = null, bool QaIdle = false)
{
    /// <summary>Per-user files of the lite edition. Next to the browser data, or inside a custom one.</summary>
    public string LocalDirectory => DataDirectory == DefaultDataDirectory ? Path.GetDirectoryName(DataDirectory)! : DataDirectory;
    private static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HccLongPhu", "BrowserData");

    public static LaunchOptions Parse(string[] args)
    {
        var config = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        // The installed lite edition keeps everything but this app and its data in HeThong.
        var installed = Path.Combine(AppContext.BaseDirectory, "HeThong", "appsettings.json");
        if (!File.Exists(config) && File.Exists(installed)) config = installed;
        var data = DefaultDataDirectory;
        var defaultData = data;
        var qa = args.Contains("--qa");
        var qaIdle = false;
        int? debugPort = null;
        System.Drawing.Size? qaSize = null;
        string? serverCaptureDirectory = null;
        string? suiteDirectory = null;
        string? cleanupQaDirectory = null;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--qa": break;
                case "--qa-idle" when qa: qaIdle = true; break;
                case "--config" when i + 1 < args.Length: config = Path.GetFullPath(args[++i]); break;
                case "--data-dir" when i + 1 < args.Length: data = Path.GetFullPath(args[++i]); break;
                case "--qa-debug-port" when qa && i + 1 < args.Length:
                    debugPort = int.Parse(args[++i]);
                    if (debugPort < 1024 || debugPort > 65535) throw new ArgumentException();
                    break;
                case "--qa-size" when qa && i + 2 < args.Length:
                    var width = int.Parse(args[++i]);
                    var height = int.Parse(args[++i]);
                    if (width < 900 || height < 640) throw new ArgumentException();
                    qaSize = new System.Drawing.Size(width, height);
                    break;
                case "--qa-server-capture" when qa && i + 1 < args.Length:
                    serverCaptureDirectory = Path.GetFullPath(args[++i]);
                    break;
                case "--qa-suite" when qa && i + 1 < args.Length:
                    suiteDirectory = Path.GetFullPath(args[++i]);
                    break;
                case "--qa-cleanup" when qa && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal):
                    cleanupQaDirectory = Path.GetFullPath(args[++i]);
                    break;
                default: throw new ArgumentException("Tham số mở ứng dụng không hợp lệ.");
            }
        }
        if (qa && !args.Contains("--data-dir"))
            throw new ArgumentException("Phiên QA cần thư mục dữ liệu riêng.");
        if (qaIdle)
        {
            var relative = Path.GetRelativePath(defaultData, data);
            if (relative == "." || (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith("..\\", StringComparison.Ordinal)))
                throw new ArgumentException("Phiên QA màn chờ cần thư mục nằm ngoài hồ sơ đang dùng.");
        }
        return new(config, data, qa, debugPort, qaSize, serverCaptureDirectory, suiteDirectory, cleanupQaDirectory, qaIdle);
    }

    internal CleanupOptions? CreateCleanupOptions(AppConfig config, string? appDirectory = null, string? localAppData = null)
    {
        if (config.CleanupApi is not { } api || (Qa && CleanupQaDirectory is null))
            return null;

        string keyDirectory = CleanupQaDirectory ?? appDirectory ?? AppContext.BaseDirectory;
        string keyFile = Path.Combine(keyDirectory, "cleanup-agent.json");
        try
        {
            using var stream = File.OpenRead(keyFile);
            using var json = JsonDocument.Parse(stream);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("Key", out var value) ||
                value.ValueKind != JsonValueKind.String || value.GetString() is not { } key ||
                !CleanupOptions.ValidKey(key))
                return null;

            if (CleanupQaDirectory is { } qaDirectory)
                return new(api, key, Path.Combine(qaDirectory, "state"), Path.Combine(qaDirectory, "files"));

            localAppData ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrEmpty(localAppData) ? null : new(api, key, Path.Combine(localAppData, "HccLongPhu", "Cleanup"), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
