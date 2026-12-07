namespace ChromeClone.Core.Bookmarks;

/// <summary>
/// 内置书签种子。仅由 App 在「书签文件不存在」的首次运行时写入，
/// Core 自身不偷偷落盘。M2 没有书签管理 UI，这些种子保证地址栏有书签可匹配。
/// </summary>
public static class BookmarkSeeder
{
    public static IReadOnlyList<BookmarkEntry> CreateDefaults(DateTimeOffset? now = null)
    {
        var timestamp = now ?? DateTimeOffset.UtcNow;
        return new List<BookmarkEntry>
        {
            new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Url = "https://www.bing.com/",
                Title = "Bing",
                CreatedTime = timestamp,
            },
            new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Url = "https://www.baidu.com/",
                Title = "百度一下",
                CreatedTime = timestamp,
            },
            new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Url = "https://developer.chrome.com/docs/",
                Title = "Chrome for Developers",
                CreatedTime = timestamp,
            },
        };
    }
}
