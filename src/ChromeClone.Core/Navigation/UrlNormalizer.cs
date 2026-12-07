using System.Globalization;

namespace ChromeClone.Core.Navigation;

/// <summary>
/// 把 URL 归一化成稳定的去重/主键字符串：scheme/host 转小写、去默认端口、
/// 根路径斜杠规整、去 fragment；path 保留大小写。file:// 单独规整。
/// 不做 punycode/IDN 转换（M2 输入基本是 ASCII host），无法解析时原样 trim 返回。
/// </summary>
public static class UrlNormalizer
{
    public static string Normalize(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var raw = url.Trim();
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            return NormalizeAbsolute(uri);
        }

        // 相对/无法解析的输入不臆造 scheme，直接返回 trim 后的原值（小写不变，保留可读性）。
        return raw;
    }

    private static string NormalizeAbsolute(Uri uri)
    {
        var scheme = uri.Scheme.ToLowerInvariant();

        if (scheme == Uri.UriSchemeFile)
        {
            // Windows 上 LocalPath 形如 "C:\Users\me\a.html"（无前导斜杠、反斜杠）。
            // 统一成正斜杠并补 file:/// 三斜杠；整体小写以稳定去重。
            var localPath = uri.LocalPath.ToLowerInvariant().Replace('\\', '/');
            return "file:///" + localPath.TrimStart('/');
        }

        var host = uri.Host.ToLowerInvariant();
        var port = IsDefaultPort(scheme, uri.Port) ? -1 : uri.Port;
        var path = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;
        var query = uri.Query ?? string.Empty; // Query 已含前导 '?'；保留大小写。

        var authority = port >= 0 ? host + ":" + port.ToString(CultureInfo.InvariantCulture) : host;
        return scheme + "://" + authority + path + query; // 刻意不含 Fragment。
    }

    private static bool IsDefaultPort(string scheme, int port)
    {
        return (scheme == Uri.UriSchemeHttp && port == 80)
            || (scheme == Uri.UriSchemeHttps && port == 443)
            || (scheme == "ftp" && port == 21)
            || (scheme == "ws" && port == 80)
            || (scheme == "wss" && port == 443);
    }

    /// <summary>
    /// 取 host（小写）用于 host 前缀/包含匹配；非绝对 URI 或 file:// 返回空串。
    /// </summary>
    public static string TryGetHost(string? url)
    {
        // loopback（localhost/127.0.0.1）同样有 host，正常返回；file:// 无网络 host。
        if (Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) && u.Scheme != Uri.UriSchemeFile)
        {
            return u.Host.ToLowerInvariant();
        }

        return string.Empty;
    }
}
