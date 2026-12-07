namespace ChromeClone.Core.Bookmarks;

/// <summary>
/// 一条书签。M2 为扁平列表（无文件夹层级）；管理 UI 不在本里程碑范围，
/// 仅提供仓储与地址栏匹配。
/// </summary>
public sealed class BookmarkEntry
{
    /// <summary>稳定唯一标识（M2 用 GUID N 格式）。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>归一化后的 URL。</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>书签显示名。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>添加时间（UTC）。</summary>
    public DateTimeOffset CreatedTime { get; set; }
}
