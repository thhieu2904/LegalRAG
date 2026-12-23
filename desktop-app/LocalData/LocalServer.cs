using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace HccLongPhu;

/// <summary>Write access for the admin app: a per-run secret cookie, refused while the app is locked.</summary>
internal sealed class AdminGate
{
    public const string Cookie = "hcc-quan-tri";
    public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private volatile bool unlocked;
    public bool Unlocked { get => unlocked; set => unlocked = value; }
    /// <summary>Opens the QR folder in Explorer. Null result = opened, otherwise the message to show.</summary>
    public Func<string, string?>? OpenFolder { get; set; }
    private int uploads;
    public bool Uploading => Volatile.Read(ref uploads) > 0;
    public void UploadStarted() => Interlocked.Increment(ref uploads);
    public void UploadEnded() => Interlocked.Decrement(ref uploads);

    public bool Matches(string? cookie) => cookie is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(cookie), Encoding.ASCII.GetBytes(Token));
}

/// <summary>
/// The small web server inside each lite app. It listens on localhost only and serves the frontend
/// pages and the same /idle-screen API as admin-service. Only the admin app passes a gate, so the
/// citizen app has no way to write.
/// </summary>
internal sealed class LocalServer : IAsyncDisposable
{
    private static readonly string[] PublicPages = ["/niem-yet", "/video-huong-dan", "/man-cho"];
    private readonly WebApplication app;
    public Uri Origin { get; }

    private LocalServer(WebApplication app, int port)
    {
        this.app = app;
        Origin = new Uri($"http://localhost:{port}/");
    }

    /// <summary>Uses the first free port from <paramref name="firstPort"/> on.</summary>
    public static async Task<LocalServer> StartAsync(LocalStore store, string webRoot, int firstPort, AdminGate? admin = null)
    {
        for (var port = firstPort; ; port++)
        {
            var app = Build(store, webRoot, port, admin);
            try
            {
                await app.StartAsync();
                return new(app, port);
            }
            catch (Exception error) when (port < firstPort + 20 && (error is IOException || error.InnerException is SocketException || error is SocketException))
            {
                await app.DisposeAsync();
            }
        }
    }

    private static WebApplication Build(LocalStore store, string webRoot, int port, AdminGate? admin)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ListenLocalhost(port);
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = LocalRules.MaxVideoBytes + 1024 * 1024;
        });
        var app = builder.Build();
        app.Use(Guard);
        if (Directory.Exists(webRoot))
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(Path.GetFullPath(webRoot)),
                ContentTypeProvider = new FileExtensionContentTypeProvider(),
                OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                    file.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
            });
        foreach (var page in admin is null ? PublicPages : [.. PublicPages, "/quan-tri"])
            app.MapGet(page, (HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "no-cache";
                return Results.File(Path.Combine(Path.GetFullPath(webRoot), "index.html"), "text/html; charset=utf-8");
            });

        app.MapGet("/health", () => Results.Ok());
        app.MapGet("/idle-screen/config", () => State(store.PublicConfig()));
        app.MapGet("/idle-screen/videos", () => Json(new { items = store.PublicVideos().Select(v => new { v.Id, v.Name, v.ContentType }) }));
        app.MapGet("/idle-screen/videos/{id:guid}", (Guid id, HttpContext context) =>
        {
            if (store.OpenVideo(id) is not { } open) throw new LocalDataException(404, "Không tìm thấy video.");
            // The file is on this disk already; do not let the browser keep a second copy.
            context.Response.Headers.CacheControl = "no-store";
            return Results.Stream(open.Stream, open.Video.ContentType, enableRangeProcessing: true);
        });
        if (admin is not null) MapAdmin(app, store, admin);
        return app;

        async Task Guard(HttpContext context, RequestDelegate next)
        {
            // Refuses other names that resolve to this machine (DNS rebinding).
            if (context.Request.Host.Host is not ("localhost" or "127.0.0.1" or "[::1]")) { context.Response.StatusCode = 400; return; }
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.XFrameOptions = "DENY";
            try
            {
                if (context.Request.Path.StartsWithSegments("/admin"))
                {
                    if (admin is null) throw new LocalDataException(404, "Không có chức năng này.");
                    if (!admin.Matches(context.Request.Cookies[AdminGate.Cookie])) throw new LocalDataException(403, "Chỉ app quản trị được dùng chức năng này.");
                    if (!admin.Unlocked) throw new LocalDataException(423, "App đang khóa. Hãy nhập mật khẩu.");
                }
                await next(context);
            }
            catch (Exception error) when (!context.Response.HasStarted && error is not OutOfMemoryException && !context.RequestAborted.IsCancellationRequested)
            {
                var (status, detail) = error switch
                {
                    LocalDataException refused => (refused.Status, refused.Message),
                    JsonException => (422, "Có ô nhập chưa hợp lệ. Kiểm tra số giây, số phút và tiêu đề."),
                    BadHttpRequestException { StatusCode: 413 } or InvalidDataException => (413, "Video lớn hơn 100 MB. Hãy nén hoặc cắt ngắn video."),
                    BadHttpRequestException bad => (bad.StatusCode, "Yêu cầu không hợp lệ."),
                    IOException { HResult: unchecked((int)0x80070070) } => (507, "Ổ đĩa đã đầy. Hãy xóa bớt tệp rồi thử lại."),
                    IOException or UnauthorizedAccessException => (503, "Không ghi được vào thư mục dữ liệu. Hãy thử lại."),
                    _ => (500, "Có lỗi trong ứng dụng. Hãy thử lại."),
                };
                context.Response.StatusCode = status;
                await context.Response.WriteAsJsonAsync(new { detail }, LocalRules.Json);
            }
        }
    }

    private static void MapAdmin(WebApplication app, LocalStore store, AdminGate gate)
    {
        app.MapGet("/admin/idle-screen/config", () => State(store.Config()));
        app.MapPut("/admin/idle-screen/config", async (HttpContext context) =>
        {
            var body = await ReadAsync<ConfigUpdate>(context);
            return State(store.SaveConfig(body.Version, body.Config));
        });
        app.MapGet("/admin/idle-screen/status", () =>
        {
            var snapshot = store.Read();
            return Json(new { health = snapshot.Health.ToString(), folder = snapshot.Folder });
        });
        app.MapGet("/admin/idle-screen/videos", () => Json(new { items = store.Videos().Select(Video) }));
        app.MapPost("/admin/idle-screen/videos", async (HttpContext context) =>
        {
            gate.UploadStarted();
            try
            {
                // The form reader spools the file to disk, so a large video never sits in memory.
                var form = await context.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = LocalRules.MaxVideoBytes + 1024 }, context.RequestAborted);
                var file = form.Files.GetFile("file") ?? throw new LocalDataException(422, "Hãy chọn tệp video.");
                await using var content = file.OpenReadStream();
                return Json(Video(await store.AddVideoAsync(content, form["name"], file.FileName, context.RequestAborted)), 201);
            }
            finally { gate.UploadEnded(); }
        });
        app.MapPatch("/admin/idle-screen/videos/{id:guid}", async (Guid id, HttpContext context) =>
            Json(Video(store.RenameVideo(id, (await ReadAsync<Rename>(context)).Name))));
        app.MapDelete("/admin/idle-screen/videos/{id:guid}", (Guid id) => { store.DeleteVideo(id); return Json(new { deleted = id }); });

        app.MapGet("/admin/idle-screen/qr", () => Json(new { stale = store.StaleQr() }));
        app.MapPut("/admin/idle-screen/qr/{id}", async (string id, HttpContext context) =>
        {
            var body = await ReadAsync<QrUpload>(context);
            return Json(new { file = store.SaveQr(id, body.Name, body.Url, body.Png).File });
        });
        app.MapGet("/admin/idle-screen/qr/{id}/file", (string id) => store.QrFile(id) is { } path
            ? Results.File(path, "image/png", Path.GetFileName(path)) : throw new LocalDataException(404, "Chưa có ảnh QR. Hãy bấm Lưu."));
        app.MapPost("/admin/idle-screen/qr/open-folder", () =>
        {
            var folder = store.Read().Folder ?? throw new LocalDataException(503, "Không thấy thư mục dữ liệu. Hãy chọn lại thư mục.");
            var path = Directory.CreateDirectory(Path.Combine(folder, "QR")).FullName;
            if (gate.OpenFolder?.Invoke(path) is { } problem) throw new LocalDataException(500, problem);
            return Json(new { folder = path });
        });

        static object Video(VideoEntry v) => new { v.Id, v.Name, v.Size, v.ContentType, v.CreatedAt };
    }

    private sealed record Rename { public required string Name { get; init; } }
    private sealed record QrUpload { public required string Name { get; init; } public required string Url { get; init; } public required byte[] Png { get; init; } }

    private static async Task<T> ReadAsync<T>(HttpContext context) where T : class =>
        await JsonSerializer.DeserializeAsync<T>(context.Request.Body, LocalRules.Json, context.RequestAborted) ?? throw new JsonException();

    private static IResult State((int Version, DateTimeOffset? UpdatedAt, IdleConfig Config) state) =>
        Json(new { state.Version, state.UpdatedAt, state.Config });

    private static IResult Json(object value, int status = 200) => Results.Json(value, LocalRules.Json, statusCode: status);

    public async ValueTask DisposeAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(limit.Token); } catch (OperationCanceledException) { }
        await app.DisposeAsync();
    }
}
