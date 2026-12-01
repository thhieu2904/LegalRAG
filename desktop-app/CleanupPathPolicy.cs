using System.Text.RegularExpressions;

namespace HccLongPhu;

internal sealed record ProtectedPaths(IReadOnlyList<string> Trees, IReadOnlyList<string> Exact);

internal static class CleanupPathPolicy
{
    private static readonly HashSet<string> SystemRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "program files", "program files (x86)", "programdata", "legalrag",
        "legalrag-source", "legalrag-desktop", "docker", "dockerdesktop", "windows.old",
        "$windows.~bt", "$windows.~ws", "$recycle.bin", "system volume information", "recovery",
        "boot", "perflogs", "documents and settings",
    };
    private static readonly HashSet<string> UserRoots = new(StringComparer.OrdinalIgnoreCase)
        { "desktop", "documents", "downloads", "pictures", "videos", "music" };
    private static readonly HashSet<string> ForbiddenChildren = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".ssh", ".docker" };
    private static readonly HashSet<string> ApplicationNames = new(StringComparer.OrdinalIgnoreCase)
        { "docker", "dockerdesktop", "docker desktop", "trung tam hcc long phu", "trung tâm hcc long phú" };
    private static readonly Regex AbsolutePath = new(
        """\A[A-Za-z]:\\[^\x00-\x1f<>:"|?*]+\z""", RegexOptions.CultureInvariant);
    private static readonly Regex ReservedName = new(
        @"\A(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ShortName = new(@"~[0-9]+(?:\.|\z)", RegexOptions.CultureInvariant);

    public static string? Check(string directory, ProtectedPaths machine)
    {
        string path = directory.Trim().Replace('/', '\\');
        if (!AbsolutePath.IsMatch(path))
            return "Nhập đường dẫn tuyệt đối trên ổ đĩa Windows cục bộ.";

        string[] parts = path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or ".." ||
            part.EndsWith(' ') || part.EndsWith('.') || ReservedName.IsMatch(part) || ShortName.IsMatch(part)))
            return "Đường dẫn chứa thành phần bị chặn hoặc là gốc ổ đĩa.";

        if (SystemRoots.Contains(parts[0]) || parts.Any(part =>
            IsForbiddenChild(part) || part.Equals("appdata", StringComparison.OrdinalIgnoreCase)))
            return "Đường dẫn thuộc thư mục hệ thống, ứng dụng hoặc dữ liệu được bảo vệ.";

        var personal = parts.AsSpan(parts[0].Equals("users", StringComparison.OrdinalIgnoreCase)
            ? Math.Min(2, parts.Length)
            : 0);
        if (personal.Length > 0 && (personal[0].Equals("onedrive", StringComparison.OrdinalIgnoreCase) ||
            personal[0].StartsWith("onedrive - ", StringComparison.OrdinalIgnoreCase)))
            personal = personal[1..];
        if (personal.Length == 0 || (personal.Length == 1 && UserRoots.Contains(personal[0])))
            return "Không được chọn thư mục người dùng hoặc thư mục cá nhân cấp cao nhất.";
        if (parts.Any(ApplicationNames.Contains))
            return "Thư mục dữ liệu Docker hoặc thư mục cài ứng dụng bị chặn.";

        path = path[..3] + string.Join('\\', parts);
        if (machine.Trees.Any(tree => IsInside(tree, path) || IsInside(path, tree)) ||
            machine.Exact.Any(exact => IsInside(path, exact)))
            return "Đường dẫn thuộc hoặc chứa thư mục được bảo vệ trên máy này.";
        return null;
    }

    public static bool IsInside(string root, string path)
    {
        root = root.TrimEnd('\\');
        path = path.TrimEnd('\\');
        return path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            (path.Length > root.Length && path[root.Length] == '\\' &&
             path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsForbiddenChild(string name) => ForbiddenChildren.Contains(name);
}
