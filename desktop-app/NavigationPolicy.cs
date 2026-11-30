namespace HccLongPhu;

internal static class NavigationPolicy
{
    public static bool SameOrigin(Uri a, Uri b) => a.Scheme == b.Scheme && a.Host == b.Host && a.Port == b.Port;

    public static bool IsProcedure(string target, string source, AppConfig config)
    {
        return Uri.TryCreate(target, UriKind.Absolute, out var uri)
            && Uri.TryCreate(source, UriKind.Absolute, out var opener)
            && SameOrigin(opener, new Uri(config.PortalUrl))
            && uri.Scheme == "https" && uri.Host == "dichvucong.gov.vn"
            && uri.AbsolutePath.TrimEnd('/') == "/tim-kiem-thu-tuc-hanh-chinh"
            && uri.Query.Contains("formalityId=", StringComparison.Ordinal);
    }

    public static bool CanNavigate(string target, bool internalPane, AppConfig config)
    {
        if (target == "about:blank") return true;
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (internalPane && SameOrigin(uri, config.ChatOrigin)) return true;
        // Public pages cannot navigate into local/private addresses or launch native protocols/files.
        if (uri.IsLoopback || uri.HostNameType != UriHostNameType.Dns || !uri.Host.Contains('.')) return false;
        return uri.Scheme == "https";
    }
}
