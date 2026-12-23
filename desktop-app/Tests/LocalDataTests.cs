using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HccLongPhu;

internal static class LocalDataTests
{
    private const string Link = "https://dichvucong.gov.vn/x?formalityId=1";
    private static readonly byte[] Mp4 = [0, 0, 0, 24, .. "ftypmp42"u8, .. Enumerable.Range(0, 5000).Select(i => (byte)i)];
    private static readonly byte[] Png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, .. new byte[200]];

    private static Procedure Item(string id, string name = "Khai sinh", string url = Link) =>
        new() { Id = id, Name = name, Group = "civil", Url = url, Selected = true, Custom = true };

    private static int StatusOf(Action action)
    {
        try { action(); return 0; }
        catch (LocalDataException error) { return error.Status; }
    }

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "hcc-local-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Rules(check);
            Store(check, Path.Combine(root, "store"));
            Damage(check, Path.Combine(root, "damage"));
            Password(check, Path.Combine(root, "password"));
            Server(check, Path.Combine(root, "server")).GetAwaiter().GetResult();
        }
        finally
        {
            for (var i = 0; i < 5 && Directory.Exists(root); i++)
                try { Directory.Delete(root, recursive: true); } catch (IOException) { Thread.Sleep(200); }
        }
    }

    private static void Rules(Action<bool, string> check)
    {
        foreach (var good in new[] { Link, "https://example.org/", "HTTPS://Example.org./a", "https://tiếngviệt.vn/x" })
            check(LocalRules.ValidLink(good), "Local: accepts link " + good.Length);
        foreach (var bad in new[] { "", "http://example.org", "https:///path", "https://localhost", "https://127.0.0.1", "https://a:b@example.org",
                     "https://@example.org", "https://example.org:70000", "https://example.org/a b", "https://example.org\\x", "https://[::1]/", "https://a.0x1/", "javascript:alert(1)" })
            check(!LocalRules.ValidLink(bad), "Local: rejects link " + bad);
        check(StatusOf(() => LocalRules.Check(LocalRules.Default)) == 0, "Local: defaults are valid");
        var points = string.Join(" ", LocalRules.Default.Slides.OfType<FeatureSlide>().SelectMany(s => s.Points.Append(s.Description)));
        check(!points.Contains("CCCD") && !points.Contains("tự đọc"), "Local: default slides do not promise CCCD filling or read-aloud");
        foreach (var bad in new[] { LocalRules.Default with { IdleMinutes = 0 }, LocalRules.Default with { AskSeconds = 9 },
                     LocalRules.Default with { Slides = [new QrSlide { Id = "a", Title = "" }] },
                     LocalRules.Default with { Slides = [new QrSlide { Id = "a", Title = "x" }, new QrSlide { Id = "a", Title = "y" }] },
                     LocalRules.Default with { Procedures = [Item("../x")] }, LocalRules.Default with { Procedures = [Item("a", " ")] },
                     LocalRules.Default with { Procedures = [Item("a", url: "http://example.org/")] } })
            check(StatusOf(() => LocalRules.Check(bad)) == 422, "Local: rejects out-of-range settings");
        check(LocalRules.FileName("Đăng ký: khai sinh / lần 2?") == "Đăng ký khai sinh lần 2", "Local: QR file name keeps Vietnamese, drops forbidden characters");
        check(LocalRules.FileName("con") == "Thu tuc con" && LocalRules.FileName("...").StartsWith("Thu tuc"), "Local: reserved and empty names are safe");
    }

    private static LocalStore Open(string root, bool create = true)
    {
        if (create) Directory.CreateDirectory(Path.Combine(root, "DuLieu"));
        return new LocalStore(new DataFolder(Path.Combine(root, "DuLieu"), Path.Combine(root, "local")), Path.Combine(root, "local"));
    }

    private static void Store(Action<bool, string> check, string root)
    {
        var store = Open(root);
        var data = Path.Combine(root, "DuLieu");
        check(store.Read().Health == StoreHealth.New && store.Config().Version == 0 && store.Config().Config == LocalRules.Default, "Local: a new folder starts with defaults");
        var config = LocalRules.Default with { IdleMinutes = 5, Procedures = [Item("a", " Khai sinh "), Item("b"), Item("c", "Khai tử")] };
        var saved = store.SaveConfig(0, config);
        check(saved.Version == 1 && saved.Config.Procedures![0].Name == "Khai sinh", "Local: first save trims names");
        check(StatusOf(() => store.SaveConfig(0, config)) == 409, "Local: an older version cannot overwrite");
        check(Open(root).Config().Config.IdleMinutes == 5, "Local: settings survive a restart");
        check(File.ReadAllText(Path.Combine(data, "cau-hinh.json")).Contains("Khai tử"), "Local: file is readable Vietnamese");

        var video = store.AddVideoAsync(new MemoryStream(Mp4), "", "Hướng dẫn.mp4").Result;
        check(video.Name == "Hướng dẫn" && video.ContentType == "video/mp4" && store.PublicVideos().Count == 1, "Local: video is added under its file name");
        check(StatusOf(() => store.AddVideoAsync(new MemoryStream("not a video at all"u8.ToArray()), "x", "x.mp4").GetAwaiter().GetResult()) == 415, "Local: content decides the type, not the extension");
        check(StatusOf(() => store.AddVideoAsync(new Endless(), "x", "x.mp4").GetAwaiter().GetResult()) == 413, "Local: video over 100 MB is refused");
        check(Directory.GetFiles(Path.Combine(data, "Video")).Length == 1, "Local: refused uploads leave no file behind");
        check(store.RenameVideo(video.Id, " Tên mới ").Name == "Tên mới" && StatusOf(() => store.RenameVideo(video.Id, " ")) == 422, "Local: rename");
        var withVideo = config with { Slides = [new VideoSlide { Id = "v", Title = "V", VideoId = video.Id }, new QrSlide { Id = "q", Title = "Q" }] };
        store.SaveConfig(1, withVideo);
        check(StatusOf(() => store.DeleteVideo(video.Id)) == 409, "Local: a video used by a slide cannot be deleted");
        var file = Path.Combine(data, "Video", video.File);
        File.Move(file, file + ".x");
        check(store.PublicConfig().Config.Slides.Count == 1 && store.Config().Config.Slides.Count == 2 && store.PublicVideos().Count == 0, "Local: a slide whose video is gone is skipped on the public screen only");
        File.Move(file + ".x", file);
        store.SaveConfig(2, config);
        using (store.OpenVideo(video.Id)!.Value.Stream)
            store.DeleteVideo(video.Id);
        check(!File.Exists(file) && StatusOf(() => store.DeleteVideo(video.Id)) == 404, "Local: a playing video can be deleted");
        check(StatusOf(() => store.SaveConfig(3, withVideo)) == 422, "Local: a slide cannot use a deleted video");

        check(store.StaleQr().Count == 3, "QR: images are missing after the first save");
        check(store.SaveQr("a", "Khai sinh", Link, Png).File == "Khai sinh.png" && store.SaveQr("b", "Khai sinh", Link, Png).File == "Khai sinh (2).png", "QR: same names get a number");
        check(StatusOf(() => store.SaveQr("c", "Tên cũ", Link, Png)) == 409 && StatusOf(() => store.SaveQr("c", "Khai tử", Link, Mp4)) == 415, "QR: image must match the saved procedure");
        store.SaveQr("c", "Khai tử", Link, Png);
        check(store.StaleQr().Count == 0, "QR: all images are current");
        File.Delete(Path.Combine(data, "QR", "Khai sinh.png"));
        check(store.StaleQr().SequenceEqual(["a"]) && store.QrFile("a") is null, "QR: a deleted image is made again");
        store.SaveConfig(3, config with { Procedures = [Item("a"), Item("b", "Khai sinh lại"), Item("c", "Khai tử", "https://example.org/")] });
        check(store.StaleQr().SequenceEqual(["a", "b", "c"]), "QR: a changed name or link makes the image stale");
        store.SaveQr("b", "Khai sinh lại", Link, Png);
        check(!File.Exists(Path.Combine(data, "QR", "Khai sinh (2).png")) && File.Exists(Path.Combine(data, "QR", "Khai sinh lại.png")), "QR: rename replaces the old file");
        store.SaveConfig(4, config with { Procedures = [Item("a")] });
        check(!File.Exists(Path.Combine(data, "QR", "Khai sinh lại.png")) && !File.Exists(Path.Combine(data, "QR", "Khai tử.png")), "QR: deleting a procedure deletes its image");
    }

    private static void Damage(Action<bool, string> check, string root)
    {
        var store = Open(root);
        var data = Path.Combine(root, "DuLieu");
        var main = Path.Combine(data, "cau-hinh.json");
        store.SaveConfig(0, LocalRules.Default with { IdleMinutes = 7, Procedures = [Item("a")] });

        File.WriteAllText(main, "{ broken");
        check(store.Read() is { Health: StoreHealth.Recovered, State.Config.IdleMinutes: 7 }, "Damage: broken file falls back to the last save");
        store.SaveConfig(1, store.Config().Config with { IdleMinutes = 8 });
        check(store.Read().Health == StoreHealth.Ok && Directory.GetFiles(data, "cau-hinh.hong-*.json").Length == 1, "Damage: saving repairs the file and keeps the broken one");
        File.WriteAllText(main, "");
        File.WriteAllText(Path.Combine(data, "cau-hinh.du-phong.json"), "x");
        check(store.Read() is { Health: StoreHealth.Recovered, State.Config.IdleMinutes: 8 }, "Damage: both files broken falls back to the copy in the profile");
        File.Delete(Path.Combine(root, "local", "cau-hinh-gan-nhat.json"));
        check(store.Read().Health == StoreHealth.Damaged && store.Config().Config == LocalRules.Default, "Damage: nothing left uses defaults");
        File.WriteAllText(main, """{"schema":1,"version":3,"videos":[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","name":"x","file":"..\\..\\secret.mp4","size":1,"content_type":"video/mp4","created_at":"2026-12-23T00:00:00Z"}]}""");
        check(store.Read().Health == StoreHealth.Damaged, "Damage: a file name cannot point outside the folder");
        File.Delete(main);
        store.SaveConfig(0, LocalRules.Default with { IdleMinutes = 9, Procedures = [Item("a")] });

        using (new FileStream(main, FileMode.Open, FileAccess.Read, FileShare.None))
            check(store.Read() is { Health: StoreHealth.Busy, State.Config.IdleMinutes: 9 } && StatusOf(() => store.SaveConfig(1, LocalRules.Default)) == 503,
                "Damage: a locked file is not treated as broken");

        var moved = Path.Combine(root, "Chỗ khác");
        Directory.Move(data, moved);
        check(!store.PrepareFirstUse() && store.Location.Find() is null, "Damage: a lost folder is never replaced by an empty one");
        var fresh = Open(Path.Combine(root, "fresh"), create: false);
        check(fresh.Read().Health == StoreHealth.MissingFolder && fresh.PrepareFirstUse() && fresh.Read().Health == StoreHealth.New, "First use: the data folder is created without asking");
        check(store.Read() is { Health: StoreHealth.MissingFolder, State.Config.IdleMinutes: 9 } && store.PublicConfig().Config.Procedures!.Count == 1, "Damage: a lost folder keeps the remembered procedures");
        check(StatusOf(() => store.SaveConfig(1, LocalRules.Default)) == 503 && !Directory.Exists(data), "Damage: a lost folder is never created silently");
        store.Location.Choose(moved);
        check(store.Read().Health == StoreHealth.Ok && Open(root, create: false).Read().Folder == moved, "Damage: the chosen folder is used by both apps");
    }

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static void Password(Action<bool, string> check, string root)
    {
        Directory.CreateDirectory(root);
        var shipped = Path.Combine(root, "mat-khau-goc.json");
        var time = new FakeTime();
        var password = new AdminPassword(shipped, Path.Combine(root, "local"), time);
        check(!password.PackageReady && !password.Open("") && !password.Open("anything"), "Password: a package without a password cannot be opened");
        File.WriteAllText(shipped, JsonSerializer.Serialize(PasswordHash.Create("shipped-test-1"), LocalRules.Json));
        password = new AdminPassword(shipped, Path.Combine(root, "local"), time);
        check(password.Open("shipped-test-1") && !password.Open("Shipped-test-1") && !password.HasOwn, "Password: shipped password opens the app at first");
        password.Set("mật khẩu riêng");
        check(password.Open("mật khẩu riêng") && !password.Open("shipped-test-1") && password.Recover("shipped-test-1"), "Password: after a change the shipped one only recovers");
        check(!File.ReadAllText(Path.Combine(root, "local", "quan-tri.json")).Contains("riêng"), "Password: only a hash is stored");
        for (var i = 0; i < 5; i++) password.Open("wrong");
        check(password.SecondsBlocked > 0 && !password.Open("mật khẩu riêng"), "Password: repeated mistakes pause the form");
        time.Now = time.Now.AddSeconds(31);
        check(password.Open("mật khẩu riêng") && AdminPassword.Problem("short") is not null, "Password: works again after the pause");
    }

    private static async Task Server(Action<bool, string> check, string root)
    {
        var store = Open(root);
        var web = Path.Combine(root, "web");
        Directory.CreateDirectory(Path.Combine(web, "assets"));
        File.WriteAllText(Path.Combine(web, "index.html"), "<html>trang</html>");
        File.WriteAllText(Path.Combine(web, "assets", "a.js"), "1");
        File.WriteAllText(Path.Combine(root, "secret.txt"), "secret");
        var gate = new AdminGate();
        await using var citizen = await LocalServer.StartAsync(store, web, 38480);
        await using var admin = await LocalServer.StartAsync(store, web, 38480, gate);
        check(citizen.Origin.Port != admin.Origin.Port, "Server: a busy port moves to the next one");
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false, UseCookies = false });

        async Task<(int Status, string Body)> Send(HttpMethod method, Uri origin, string path, HttpContent? content = null, string? cookie = null, string? host = null)
        {
            using var request = new HttpRequestMessage(method, new Uri(origin, path)) { Content = content };
            if (cookie is not null) request.Headers.Add("Cookie", $"{AdminGate.Cookie}={cookie}");
            if (host is not null) request.Headers.Host = host;
            using var response = await http.SendAsync(request);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        StringContent Body(object value) => new(JsonSerializer.Serialize(value, LocalRules.Json), Encoding.UTF8, "application/json");

        foreach (var page in new[] { "niem-yet?desktop=1", "video-huong-dan", "man-cho" })
            check((await Send(HttpMethod.Get, citizen.Origin, page)).Body.Contains("trang"), "Server: citizen page " + page);
        check((await Send(HttpMethod.Get, citizen.Origin, "quan-tri")).Status == 404 && (await Send(HttpMethod.Get, admin.Origin, "quan-tri")).Status == 200, "Server: admin page exists only in the admin app");
        check((await Send(HttpMethod.Get, citizen.Origin, "..%2fsecret.txt")).Status == 404 && (await Send(HttpMethod.Get, citizen.Origin, "assets/a.js")).Body == "1", "Server: only the web folder is served");
        check((await Send(HttpMethod.Get, citizen.Origin, "idle-screen/config", host: "evil.example")).Status == 400, "Server: other host names are refused");
        var config = await Send(HttpMethod.Get, citizen.Origin, "idle-screen/config");
        check(IdleSettings.Parse(config.Body) == new IdleSettings(true, 2, 20), "Server: the app reads its idle timing");

        gate.Unlocked = true;
        check((await Send(HttpMethod.Put, citizen.Origin, "admin/idle-screen/config", Body(new { version = 0, config = LocalRules.Default }), gate.Token)).Status == 404, "Server: the citizen app cannot write");
        check((await Send(HttpMethod.Get, admin.Origin, "admin/idle-screen/config")).Status == 403 && (await Send(HttpMethod.Get, admin.Origin, "admin/idle-screen/config", cookie: "x")).Status == 403, "Server: other programs cannot use the admin API");
        gate.Unlocked = false;
        check((await Send(HttpMethod.Get, admin.Origin, "admin/idle-screen/config", cookie: gate.Token)).Status == 423, "Server: locked app refuses");
        gate.Unlocked = true;
        var put = await Send(HttpMethod.Put, admin.Origin, "admin/idle-screen/config", Body(new { version = 0, config = LocalRules.Default with { IdleMinutes = 3, Procedures = [Item("a")] } }), gate.Token);
        check(put.Status == 200 && put.Body.Contains("\"version\": 1"), "Server: admin saves");
        check((await Send(HttpMethod.Get, citizen.Origin, "idle-screen/config")).Body.Contains("\"idle_minutes\": 3"), "Server: the citizen app sees the save at once");
        foreach (var bad in new[] { "{", "null", """{"version":1}""", """{"version":1,"config":{"idle_minutes":2.5}}""", """{"version":1,"config":{"slides":[{"kind":"other","id":"a","title":"x"}]}}""", """{"version":1,"config":{"slides":null}}""" })
            check((await Send(HttpMethod.Put, admin.Origin, "admin/idle-screen/config", new StringContent(bad), gate.Token)).Status == 422, "Server: rejects body " + bad.Length);

        using var form = new MultipartFormDataContent { { new ByteArrayContent(Mp4), "file", "thu.mp4" }, { new StringContent("Video thử"), "name" } };
        var upload = await Send(HttpMethod.Post, admin.Origin, "admin/idle-screen/videos", form, gate.Token);
        check(upload.Status == 201 && upload.Body.Contains("Video thử") && !gate.Uploading, "Server: upload");
        var id = store.Videos()[0].Id;
        using (var range = new HttpRequestMessage(HttpMethod.Get, new Uri(citizen.Origin, $"idle-screen/videos/{id}")) { Headers = { Range = new RangeHeaderValue(100, 199) } })
        using (var part = await http.SendAsync(range))
            check(part.StatusCode == HttpStatusCode.PartialContent && (await part.Content.ReadAsByteArrayAsync()).SequenceEqual(Mp4[100..200]), "Server: video plays by range");
        check((await Send(HttpMethod.Get, citizen.Origin, $"idle-screen/videos/{Guid.NewGuid()}")).Status == 404, "Server: unknown video");
        check((await Send(HttpMethod.Put, admin.Origin, "admin/idle-screen/qr/a", Body(new { name = "Khai sinh", url = Link, png = Png }), gate.Token)).Status == 200, "Server: QR image is stored");
        check((await Send(HttpMethod.Get, admin.Origin, "admin/idle-screen/qr/a/file", cookie: gate.Token)).Status == 200, "Server: QR image downloads");
        gate.OpenFolder = path => "Mở tay: " + path;
        check((await Send(HttpMethod.Post, admin.Origin, "admin/idle-screen/qr/open-folder", cookie: gate.Token)).Body.Contains("Mở tay"), "Server: a failed open shows the path");
    }

    /// <summary>A stream that starts like an MP4 and never ends.</summary>
    private sealed class Endless : Stream
    {
        private bool started;
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!started) { started = true; Mp4.AsSpan(0, 16).CopyTo(buffer.AsSpan(offset)); }
            return count;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
