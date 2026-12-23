using System.Text.Json;

namespace HccLongPhu;

/// <summary>Finds the data folder: the one the staff member chose, otherwise the one next to the app.</summary>
internal sealed class DataFolder(string besideApp, string localDirectory)
{
    private string ChoiceFile => Path.Combine(localDirectory, "duong-dan.json");
    public string BesideApp { get; } = Path.GetFullPath(besideApp);

    public string? Find()
    {
        try
        {
            if (File.Exists(ChoiceFile) && JsonSerializer.Deserialize<string>(File.ReadAllText(ChoiceFile)) is { Length: > 0 } chosen
                && Path.IsPathFullyQualified(chosen) && Directory.Exists(chosen)) return chosen;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return Directory.Exists(BesideApp) ? BesideApp : null;
    }

    public bool HasChoice => File.Exists(ChoiceFile);

    public void Choose(string folder)
    {
        Directory.CreateDirectory(localDirectory);
        File.WriteAllText(ChoiceFile, JsonSerializer.Serialize(Path.GetFullPath(folder)));
    }
}

internal enum StoreHealth
{
    Ok,
    /// <summary>The folder has no settings yet.</summary>
    New,
    /// <summary>cau-hinh.json is damaged or gone; the latest saved copy is used.</summary>
    Recovered,
    /// <summary>cau-hinh.json is damaged and there is no copy.</summary>
    Damaged,
    /// <summary>The folder was moved, deleted or its drive is gone.</summary>
    MissingFolder,
    /// <summary>Another program holds the file. Nothing is known to be wrong with it.</summary>
    Busy,
}

internal sealed record StoreSnapshot(LocalState State, StoreHealth Health, string? Folder);

/// <summary>
/// cau-hinh.json, Video\ and QR\ in the data folder. The admin app is the only writer; the citizen
/// app reads. A copy of the last good settings stays in the Windows profile for a lost folder.
/// </summary>
internal sealed class LocalStore(DataFolder location, string localDirectory)
{
    private const string MainName = "cau-hinh.json";
    private const string BackupName = "cau-hinh.du-phong.json";
    private readonly object gate = new();
    private string MemoryFile => Path.Combine(localDirectory, "cau-hinh-gan-nhat.json");
    private string? remembered;

    public DataFolder Location { get; } = location;

    /// <summary>
    /// Creates the data folder on a machine that never had one. A folder that was saved to or
    /// chosen before is missing for another reason, so it is never replaced by an empty one here.
    /// </summary>
    public bool PrepareFirstUse()
    {
        if (Location.Find() is not null) return true;
        if (Location.HasChoice || File.Exists(MemoryFile)) return false;
        try { Directory.CreateDirectory(Location.BesideApp); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    public StoreSnapshot Read()
    {
        lock (gate)
        {
            var folder = Location.Find();
            if (folder is null) return new(ReadFile(MemoryFile) ?? new(), StoreHealth.MissingFolder, null);
            var main = Path.Combine(folder, MainName);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (ReadFile(main) is { } state)
                    {
                        Remember(state);
                        return new(state, StoreHealth.Ok, folder);
                    }
                    break;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (attempt < 4) { Thread.Sleep(60); continue; }
                    return new(Fallback(folder) ?? new(), StoreHealth.Busy, folder);
                }
            }
            if (Fallback(folder) is { } copy) return new(copy, StoreHealth.Recovered, folder);
            return new(new(), File.Exists(main) ? StoreHealth.Damaged : StoreHealth.New, folder);
        }
    }

    public (int Version, DateTimeOffset? UpdatedAt, IdleConfig Config) Config()
    {
        var state = Read().State;
        return (state.Version, state.UpdatedAt, state.Config ?? LocalRules.Default);
    }

    /// <summary>What the public screen shows: a slide whose video file is gone is left out.</summary>
    public (int Version, DateTimeOffset? UpdatedAt, IdleConfig Config) PublicConfig()
    {
        var snapshot = Read();
        var playable = Playable(snapshot).Select(v => v.Id).ToHashSet();
        var config = snapshot.State.Config ?? LocalRules.Default;
        return (snapshot.State.Version, snapshot.State.UpdatedAt,
            config with { Slides = [.. config.Slides.Where(s => s is not VideoSlide { VideoId: { } id } || playable.Contains(id))] });
    }

    public (int Version, DateTimeOffset? UpdatedAt, IdleConfig Config) SaveConfig(int version, IdleConfig config)
    {
        config = LocalRules.Check(config);
        var saved = Change((state, folder) =>
        {
            if (state.Version != version) throw new LocalDataException(409, "Cấu hình vừa được thay đổi ở nơi khác. Hãy tải lại trang.");
            var known = state.Videos.Select(v => v.Id).ToHashSet();
            if (config.Slides.OfType<VideoSlide>().Any(s => s.VideoId is { } id && !known.Contains(id)))
                throw new LocalDataException(422, "Có slide dùng video đã bị xóa. Hãy chọn video khác.");
            var ids = config.Procedures?.Select(p => p.Id).ToHashSet();
            return state with
            {
                Version = version + 1, UpdatedAt = DateTimeOffset.UtcNow, Config = config,
                Qr = ids is null ? state.Qr : state.Qr.Where(q => ids.Contains(q.Key)).ToDictionary(),
            };
        }, out var before, out var folder);
        foreach (var old in before.Qr.Where(q => !saved.Qr.ContainsKey(q.Key))) TryDelete(Path.Combine(folder, "QR", old.Value.File));
        return (saved.Version, saved.UpdatedAt, config);
    }

    // ---- Videos ----

    /// <summary>Every video for the admin list, newest first.</summary>
    public IReadOnlyList<VideoEntry> Videos() => [.. Read().State.Videos.OrderByDescending(v => v.CreatedAt)];

    public IReadOnlyList<VideoEntry> PublicVideos() => [.. Playable(Read()).OrderByDescending(v => v.CreatedAt)];

    private static IEnumerable<VideoEntry> Playable(StoreSnapshot snapshot) =>
        snapshot.Folder is { } folder ? snapshot.State.Videos.Where(v => File.Exists(VideoPath(folder, v))) : [];

    /// <summary>Opens a video so that it can still be renamed or deleted while it plays.</summary>
    public (FileStream Stream, VideoEntry Video)? OpenVideo(Guid id)
    {
        var snapshot = Read();
        if (snapshot.Folder is null || snapshot.State.Videos.FirstOrDefault(v => v.Id == id) is not { } video) return null;
        try
        {
            return (new FileStream(VideoPath(snapshot.Folder, video), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true), video);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public async Task<VideoEntry> AddVideoAsync(Stream content, string? name, string? fileName, CancellationToken cancel = default)
    {
        var title = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(fileName ?? "").Trim() : name.Trim();
        title = title.Length == 0 ? "Video" : title.Length > 120 ? title[..120] : title;
        var folder = Location.Find() ?? throw Missing();
        var id = Guid.NewGuid();
        var directory = Directory.CreateDirectory(Path.Combine(folder, "Video")).FullName;
        var temporary = Path.Combine(directory, id + ".tam");
        string? final = null;
        try
        {
            long size = 0;
            var head = new byte[16];
            var headLength = 0;
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                var buffer = new byte[256 * 1024];
                for (int read; (read = await content.ReadAsync(buffer, cancel)) > 0;)
                {
                    if ((size += read) > LocalRules.MaxVideoBytes) throw new LocalDataException(413, "Video lớn hơn 100 MB. Hãy nén hoặc cắt ngắn video.");
                    if (headLength < head.Length)
                    {
                        var take = Math.Min(head.Length - headLength, read);
                        buffer.AsSpan(0, take).CopyTo(head.AsSpan(headLength));
                        headLength += take;
                    }
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                }
            }
            if (LocalRules.SniffVideo(head.AsSpan(0, headLength)) is not { } kind) throw new LocalDataException(415, "Chỉ nhận video MP4 hoặc WebM.");
            var video = new VideoEntry(id, title, $"{id}.{kind.Extension}", size, kind.Type, DateTimeOffset.UtcNow);
            final = VideoPath(folder, video);
            File.Move(temporary, final);
            Change((state, current) => current == folder ? state with { Videos = [.. state.Videos, video] } : throw Missing(), out _, out _);
            return video;
        }
        catch
        {
            TryDelete(temporary);
            if (final is not null) TryDelete(final);
            throw;
        }
    }

    public VideoEntry RenameVideo(Guid id, string? name)
    {
        var title = LocalRules.CheckVideoName(name);
        var saved = Change((state, _) => state.Videos.Any(v => v.Id == id)
            ? state with { Videos = [.. state.Videos.Select(v => v.Id == id ? v with { Name = title } : v)] }
            : throw new LocalDataException(404, "Không tìm thấy video."), out _, out _);
        return saved.Videos.First(v => v.Id == id);
    }

    public void DeleteVideo(Guid id)
    {
        Change((state, _) =>
        {
            if (state.Videos.All(v => v.Id != id)) throw new LocalDataException(404, "Không tìm thấy video.");
            if ((state.Config ?? LocalRules.Default).Slides.OfType<VideoSlide>().Any(s => s.VideoId == id))
                throw new LocalDataException(409, "Video đang được dùng trong một slide. Hãy bỏ khỏi slide và lưu trước khi xóa.");
            return state with { Videos = [.. state.Videos.Where(v => v.Id != id)] };
        }, out var before, out var folder);
        TryDelete(VideoPath(folder, before.Videos.First(v => v.Id == id)));
    }

    // ---- QR images ----

    /// <summary>Ids of saved procedures whose image is missing or was drawn from an older name or link.</summary>
    public IReadOnlyList<string> StaleQr()
    {
        var snapshot = Read();
        if (snapshot.Folder is null || snapshot.State.Config?.Procedures is not { } procedures) return [];
        return [.. procedures.Where(p => !snapshot.State.Qr.TryGetValue(p.Id, out var qr) || qr.Name != p.Name || qr.Url != p.Url
            || !File.Exists(Path.Combine(snapshot.Folder, "QR", qr.File))).Select(p => p.Id)];
    }

    public QrEntry SaveQr(string id, string name, string url, byte[] png)
    {
        if (png.Length is < 100 or > 5 * 1024 * 1024 || !png.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]))
            throw new LocalDataException(415, "Ảnh QR không hợp lệ.");
        var saved = Change((state, folder) =>
        {
            // The image must match what is saved now, not an older draft.
            if (state.Config?.Procedures?.FirstOrDefault(p => p.Id == id) is not { } procedure || procedure.Name != name || procedure.Url != url)
                throw new LocalDataException(409, "Thủ tục vừa thay đổi. Hãy lưu lại.");
            var taken = state.Qr.Where(q => q.Key != id).Select(q => q.Value.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var label = LocalRules.FileName(name);
            var file = label + ".png";
            for (var number = 2; taken.Contains(file); number++) file = $"{label} ({number}).png";
            var directory = Directory.CreateDirectory(Path.Combine(folder, "QR")).FullName;
            WriteFile(Path.Combine(directory, file), png);
            return state with { Qr = new Dictionary<string, QrEntry>(state.Qr) { [id] = new(file, name, url) } };
        }, out var before, out var data);
        if (before.Qr.TryGetValue(id, out var old) && !old.File.Equals(saved.Qr[id].File, StringComparison.OrdinalIgnoreCase))
            TryDelete(Path.Combine(data, "QR", old.File));
        return saved.Qr[id];
    }

    public string? QrFile(string id)
    {
        var snapshot = Read();
        if (snapshot.Folder is null || !snapshot.State.Qr.TryGetValue(id, out var qr)) return null;
        var path = Path.Combine(snapshot.Folder, "QR", qr.File);
        return File.Exists(path) ? path : null;
    }

    // ---- Files ----

    private LocalState Change(Func<LocalState, string, LocalState> edit, out LocalState before, out string folder)
    {
        lock (gate)
        {
            var snapshot = Read();
            folder = snapshot.Folder ?? throw Missing();
            if (snapshot.Health == StoreHealth.Busy) throw new LocalDataException(503, "Tệp cấu hình đang bị chương trình khác giữ. Hãy thử lại.");
            before = snapshot.State;
            var next = edit(before, folder);
            var main = Path.Combine(folder, MainName);
            // Keep a damaged file for inspection instead of overwriting it.
            if (snapshot.Health is StoreHealth.Recovered or StoreHealth.Damaged && File.Exists(main))
                File.Move(main, Path.Combine(folder, $"cau-hinh.hong-{DateTime.Now:yyyyMMdd-HHmmss}.json"), overwrite: true);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(next, LocalRules.Json);
            WriteFile(main, bytes);
            try { WriteFile(Path.Combine(folder, BackupName), bytes); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            Remember(next);
            return next;
        }
    }

    private LocalState? Fallback(string folder)
    {
        foreach (var path in new[] { Path.Combine(folder, BackupName), MemoryFile })
        {
            try { if (ReadFile(path) is { } state) return state; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>Null when the file is missing or its content is not usable. IO errors are thrown.</summary>
    private static LocalState? ReadFile(string path)
    {
        byte[] bytes;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            bytes = copy.ToArray();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
        try
        {
            var state = JsonSerializer.Deserialize<LocalState>(bytes, LocalRules.Json);
            if (state is not { Schema: 1, Version: >= 0 }) return null;
            var safe = state.Videos.All(v => v.File == Path.GetFileName(v.File)) && state.Qr.Values.All(q => q.File == Path.GetFileName(q.File));
            return !safe ? null : state.Config is null ? state : state with { Config = LocalRules.Check(state.Config) };
        }
        catch (Exception error) when (error is JsonException or LocalDataException or NotSupportedException) { return null; }
    }

    private void Remember(LocalState state)
    {
        var text = JsonSerializer.Serialize(state, LocalRules.Json);
        if (text == remembered) return;
        try
        {
            Directory.CreateDirectory(localDirectory);
            WriteFile(MemoryFile, System.Text.Encoding.UTF8.GetBytes(text));
            remembered = text;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void WriteFile(string path, byte[] bytes)
    {
        var temporary = $"{path}.{Environment.ProcessId}.tam";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            for (var attempt = 0; ; attempt++)
            {
                try { File.Move(temporary, path, overwrite: true); return; }
                catch (Exception error) when (attempt < 5 && error is IOException or UnauthorizedAccessException) { Thread.Sleep(80); }
            }
        }
        catch { TryDelete(temporary); throw; }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static string VideoPath(string folder, VideoEntry video) => Path.Combine(folder, "Video", video.File);
    private static LocalDataException Missing() => new(503, "Không thấy thư mục dữ liệu. Hãy chọn lại thư mục.");
}
