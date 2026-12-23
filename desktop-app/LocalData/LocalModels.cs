using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HccLongPhu;

/// <summary>A refused request. The message is shown to the staff member as it is.</summary>
internal sealed class LocalDataException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

// The lite edition keeps the idle screen, posted procedures and guide videos in one folder on
// this machine. Shapes and limits mirror admin-service/src/idle/models.py, so the same frontend
// pages work against both.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(QrSlide), "qr")]
[JsonDerivedType(typeof(VideoSlide), "video")]
[JsonDerivedType(typeof(FeatureSlide), "feature")]
internal abstract record Slide
{
    public required string Id { get; init; }
    public bool Enabled { get; init; } = true;
    public required string Title { get; init; }
}

internal sealed record QrSlide : Slide
{
    public int Seconds { get; init; } = 30;
}

internal sealed record VideoSlide : Slide
{
    public Guid? VideoId { get; init; }
    /// <summary>0 = advance when the video ends.</summary>
    public int MaxSeconds { get; init; }
    public bool Sound { get; init; }
}

internal sealed record FeatureSlide : Slide
{
    public string Description { get; init; } = "";
    public IReadOnlyList<string> Points { get; init; } = [];
    public string TabName { get; init; } = "Chat AI";
    public string Icon { get; init; } = "chat";
    public string Image { get; init; } = "";
    public int Seconds { get; init; } = 12;
}

internal sealed record Procedure
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Group { get; init; }
    public required string Url { get; init; }
    public required bool Selected { get; init; }
    public required bool Custom { get; init; }
}

internal sealed record IdleConfig
{
    public bool Enabled { get; init; } = true;
    public int IdleMinutes { get; init; } = 2;
    public int AskSeconds { get; init; } = 20;
    /// <summary>Null = the catalog built into the frontend.</summary>
    public IReadOnlyList<Procedure>? Procedures { get; init; }
    public IReadOnlyList<Slide> Slides { get; init; } = [];
}

internal sealed record ConfigUpdate
{
    public required int Version { get; init; }
    public required IdleConfig Config { get; init; }
}

internal sealed record VideoEntry(Guid Id, string Name, string File, long Size, string ContentType, DateTimeOffset CreatedAt);

/// <summary>A QR image on disk and the procedure name and link it was drawn from.</summary>
internal sealed record QrEntry(string File, string Name, string Url);

/// <summary>Everything in cau-hinh.json. Version 0 means the settings were never saved.</summary>
internal sealed record LocalState
{
    public int Schema { get; init; } = 1;
    public int Version { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public IdleConfig? Config { get; init; }
    public IReadOnlyList<VideoEntry> Videos { get; init; } = [];
    public IReadOnlyDictionary<string, QrEntry> Qr { get; init; } = new Dictionary<string, QrEntry>();
}

internal static partial class LocalRules
{
    public const long MaxVideoBytes = 100L * 1024 * 1024;
    private static readonly string[] TabNames = ["Văn bản thường gặp", "Cổng Dịch vụ công", "Chat AI", "Tra cứu hồ sơ", "Thủ tục niêm yết", "Video hướng dẫn"];
    private static readonly string[] Groups = ["civil", "certification", "business", "land"];
    private static readonly string[] Icons = ["chat", "portal", "dvc", "lookup", "form"];
    private static readonly string[] Images = ["", "chat", "portal", "portal-full"];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.Strict,
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    /// <summary>Shown until the first save. The chat slide leaves out what the MISA page does not do.</summary>
    public static readonly IdleConfig Default = new()
    {
        Slides =
        [
            new QrSlide { Id = "qr", Title = "Bảng QR" },
            new VideoSlide { Id = "video", Title = "Video hướng dẫn" },
            new FeatureSlide { Id = "feature-chat", Title = "Chat AI pháp luật", Icon = "chat", TabName = "Chat AI",
                Description = "Gõ câu hỏi bằng lời của bạn. AI trả lời dựa trên văn bản pháp luật và chỉ rõ nguồn trích dẫn.",
                Points = ["Hỏi về thủ tục, giấy tờ và quy định", "Xem điều luật được trích dẫn ngay trong câu trả lời"] },
            new FeatureSlide { Id = "feature-portal", Title = "Thủ tục thường gặp", Icon = "portal", Image = "portal", TabName = "Văn bản thường gặp",
                Description = "Tìm nhanh 20 thủ tục hay làm nhất tại xã, xem giấy tờ cần chuẩn bị và cách thực hiện.",
                Points = ["Tìm theo tên, có dấu hoặc không dấu", "Chia theo nhóm Hộ tịch, Chứng thực, Kinh doanh, Đất đai",
                    "Mở thẳng trang thủ tục trên Cổng Dịch vụ công"] },
            new FeatureSlide { Id = "feature-dvc", Title = "Nộp hồ sơ trực tuyến", Icon = "dvc", Image = "portal-full", TabName = "Cổng Dịch vụ công",
                Description = "Đăng nhập VNeID trên Cổng Dịch vụ công Quốc gia để nộp hồ sơ ngay tại kiosk.",
                Points = ["Không cần xếp hàng chờ nộp giấy", "Thông tin được xóa khi bạn rời kiosk", "Tra cứu tiến độ ở tab Tra cứu hồ sơ"] },
        ],
    };

    /// <summary>Trims names and links, then throws a 422 with a readable reason for anything out of range.</summary>
    public static IdleConfig Check(IdleConfig config)
    {
        Require(config.IdleMinutes is >= 1 and <= 120, "Thời gian chờ phải từ 1 đến 120 phút.");
        Require(config.AskSeconds is >= 10 and <= 120, "Thời gian hỏi phải từ 10 đến 120 giây.");
        Require(config.Slides.Count <= 30, "Tối đa 30 slide.");
        Require(config.Slides.Select(s => s.Id).Distinct().Count() == config.Slides.Count, "Mỗi slide cần một mã riêng.");
        foreach (var slide in config.Slides)
        {
            Require(IdPattern().IsMatch(slide.Id), "Mã slide không hợp lệ.");
            Require(slide.Title.Length is >= 1 and <= 120, "Tiêu đề slide phải có từ 1 đến 120 ký tự.");
            Require(slide switch
            {
                QrSlide qr => qr.Seconds is >= 5 and <= 600,
                VideoSlide video => video.MaxSeconds is >= 0 and <= 3600,
                FeatureSlide feature => feature.Seconds is >= 5 and <= 600,
                _ => false,
            }, $"Số giây của slide \"{slide.Title}\" không hợp lệ.");
            if (slide is FeatureSlide f)
                Require(f.Description.Length <= 400 && f.Points.Count <= 5 && f.Points.All(p => p is { Length: <= 120 })
                    && TabNames.Contains(f.TabName) && Icons.Contains(f.Icon) && Images.Contains(f.Image),
                    $"Nội dung slide \"{slide.Title}\" không hợp lệ.");
        }
        if (config.Procedures is not { } procedures) return config;
        Require(procedures.Count <= 200, "Tối đa 200 thủ tục.");
        Require(procedures.Select(p => p.Id).Distinct().Count() == procedures.Count, "Mỗi thủ tục cần một mã riêng.");
        var clean = procedures.Select(p => p with { Name = p.Name.Trim(), Url = p.Url.Trim() }).ToArray();
        foreach (var item in clean)
        {
            Require(IdPattern().IsMatch(item.Id) && Groups.Contains(item.Group), "Mã hoặc nhóm thủ tục không hợp lệ.");
            Require(item.Name.Length is >= 1 and <= 160, "Tên thủ tục phải có từ 1 đến 160 ký tự.");
            Require(ValidLink(item.Url), $"Liên kết của \"{item.Name}\" phải dùng HTTPS, có tên miền và không chứa thông tin đăng nhập.");
        }
        return config with { Procedures = clean };
    }

    public static string CheckVideoName(string? name)
    {
        var value = (name ?? "").Trim();
        Require(value.Length is >= 1 and <= 120, "Tên video phải có từ 1 đến 120 ký tự.");
        return value;
    }

    public static bool ValidLink(string value)
    {
        if (Encoding.UTF8.GetByteCount(value) > 2000 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\')) return false;
        if (!value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || value.Split('/')[2].IndexOfAny(['@', '%']) >= 0) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.HostNameType != UriHostNameType.Dns || uri.Port == 0) return false;
        var labels = uri.IdnHost.TrimEnd('.').Split('.');
        return labels.Length >= 2 && labels.Sum(l => l.Length + 1) <= 254 && !NumericLabel().IsMatch(labels[^1]) && labels.All(l => HostLabel().IsMatch(l));
    }

    /// <summary>Type from the first bytes. The declared type and file extension are not trusted.</summary>
    public static (string Type, string Extension)? SniffVideo(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 8 && head[4..8].SequenceEqual("ftyp"u8)) return ("video/mp4", "mp4");
        if (head.Length >= 4 && head[..4].SequenceEqual((ReadOnlySpan<byte>)[0x1a, 0x45, 0xdf, 0xa3])) return ("video/webm", "webm");
        return null;
    }

    /// <summary>A Windows file name made from a procedure name, without extension.</summary>
    public static string FileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Join(" ", new string(name.Select(c => invalid.Contains(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        clean = (clean.Length > 80 ? clean[..80] : clean).Trim(' ', '.');
        return clean.Length == 0 || ReservedName().IsMatch(clean) ? "Thu tuc " + clean : clean;
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new LocalDataException(422, message);
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}\\z")] private static partial Regex IdPattern();
    [GeneratedRegex("^(?:[0-9]+|0x[0-9a-f]+)\\z", RegexOptions.IgnoreCase)] private static partial Regex NumericLabel();
    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\\z", RegexOptions.IgnoreCase)] private static partial Regex HostLabel();
    [GeneratedRegex("^(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\\..*)?\\z", RegexOptions.IgnoreCase)] private static partial Regex ReservedName();
}
