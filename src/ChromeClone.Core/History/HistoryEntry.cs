namespace ChromeClone.Core.History;

/// <summary>
/// 一条历史记录，字段对齐 Chromium urls 表（url 主键、visit_count、typed_count、
/// last_visit_time、hidden）。M2 用 DateTimeOffset UTC 持久化；Chromium 微秒纪元
/// （1601 起）只在 M3 SQLite 导入边界换算，这里不引入。
/// 可变属性 + 无参构造，便于 System.Text.Json 往返（与 Session 模型同风格）。
/// </summary>
public sealed class HistoryEntry
{
    /// <summary>归一化后的 URL，作为主键（见 UrlNormalizer）。</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>最近一次导航拿到的页面标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>总访问次数（对齐 visit_count）。</summary>
    public int VisitCount { get; set; }

    /// <summary>从地址栏键入导航的次数（对齐 typed_count）。</summary>
    public int TypedCount { get; set; }

    /// <summary>最近访问时间（UTC）。</summary>
    public DateTimeOffset LastVisitTime { get; set; }

    /// <summary>首次入库时间（UTC）。</summary>
    public DateTimeOffset CreatedTime { get; set; }

    /// <summary>是否隐藏（删除时置位，淘汰时优先清理），对齐 hidden。</summary>
    public bool Hidden { get; set; }
}
