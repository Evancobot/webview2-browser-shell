using System.Text.Json.Serialization;

namespace ChromeClone.Core.Bookmarks;

/// <summary>
/// 一条书签（M3 起为树形节点）。M2 的扁平链接默认 <see cref="BookmarkNodeType.Url"/>、
/// 位于根（<see cref="ParentId"/> 为 null）、<see cref="Position"/> 为 0；新增字段均带默认值，
/// 旧 JSON 缺字段反序列化即取默认，且默认值不写出，保证 M2 序列化格式与既有测试不回归。
/// </summary>
public sealed class BookmarkEntry
{
    /// <summary>稳定唯一标识（M2 用 GUID N 格式；导入 Chromium 时优先沿用源 guid）。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>归一化后的 URL；文件夹节点为空。</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>书签显示名（对应 Chromium 的 name）。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>添加时间（UTC）。</summary>
    public DateTimeOffset CreatedTime { get; set; }

    /// <summary>父文件夹 Id；null 表示挂在根下的顶层节点。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? ParentId { get; set; }

    /// <summary>节点类型，默认链接。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public BookmarkNodeType Type { get; set; } = BookmarkNodeType.Url;

    /// <summary>在同级子节点中的顺序（从 0 起）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Position { get; set; }
}
