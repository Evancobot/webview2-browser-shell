using ChromeClone.Core.Navigation;

namespace ChromeClone.Core.Shortcuts;

/// <summary>
/// 一条 Omnibox 捷径，字段对齐 Chromium omni_box_shortcuts 表。
/// 用户提交某个建议项时命中则 NumberOfHits++ 并刷新 LastAccessTime，不存在则插入。
/// </summary>
public sealed class ShortcutEntry
{
    /// <summary>用户当时输入的文本（主键，大小写不敏感）。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Tab 补全时填回地址栏的串。</summary>
    public string FillIntoEdit { get; set; } = string.Empty;

    /// <summary>最终导航的目标 URL（归一化）。</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>主显示文本（通常是标题）。</summary>
    public string Contents { get; set; } = string.Empty;

    /// <summary>副显示文本（通常是 URL）。</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>产生该捷径的导航 transition。</summary>
    public PageTransition Transition { get; set; } = PageTransition.Typed;

    /// <summary>关键字前缀触发词（若有）。</summary>
    public string? Keyword { get; set; }

    /// <summary>最近一次命中时间（UTC）。</summary>
    public DateTimeOffset LastAccessTime { get; set; }

    /// <summary>累计命中次数（对齐 number_of_hits）。</summary>
    public int NumberOfHits { get; set; }
}
