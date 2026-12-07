namespace ChromeClone.Core.Bookmarks;

/// <summary>
/// 书签节点类型。M2 只有扁平链接；M3 起支持文件夹层级，用以还原
/// Chromium Bookmarks 的 bookmark_bar / other / synced 三棵子树。
/// </summary>
public enum BookmarkNodeType
{
    /// <summary>链接节点（含 URL）。默认值，保持与 M2 扁平书签兼容。</summary>
    Url = 0,

    /// <summary>文件夹节点（无 URL，可含子节点）。</summary>
    Folder = 1,
}
