namespace ChromeClone.Data.Import;

/// <summary>
/// 定位本机 Chromium 系浏览器的 Default 配置目录（Edge / Chrome）。
/// 只读取路径、不打开文件；不存在的浏览器跳过，不抛异常。
/// </summary>
public static class ChromiumProfileLocator
{
    /// <summary>定位到的一个可导入配置（浏览器名 + 配置目录绝对路径）。</summary>
    public sealed record ChromiumProfile(string BrowserName, string ProfileDirectory)
    {
        /// <summary>History SQLite 文件路径（未必存在，调用方需再校验）。</summary>
        public string HistoryPath => Path.Combine(ProfileDirectory, "History");

        /// <summary>Bookmarks JSON 文件路径（未必存在，调用方需再校验）。</summary>
        public string BookmarksPath => Path.Combine(ProfileDirectory, "Bookmarks");
    }

    /// <summary>
    /// 返回当前机器上存在配置目录的浏览器配置（Edge 优先，再 Chrome）。
    /// 找不到任何配置返回空列表，不抛异常。
    /// </summary>
    public static IReadOnlyList<ChromiumProfile> LocateAvailable()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            new ChromiumProfile("Microsoft Edge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data", "Default")),
            new ChromiumProfile("Google Chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data", "Default")),
        };

        return candidates.Where(p => Directory.Exists(p.ProfileDirectory)).ToArray();
    }
}
