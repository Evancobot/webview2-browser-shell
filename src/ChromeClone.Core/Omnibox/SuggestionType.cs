namespace ChromeClone.Core.Omnibox;

/// <summary>建议来源分组，对应计划 M2 的四类下拉建议。</summary>
public enum SuggestionType
{
    /// <summary>历史匹配（urls 表信号）。</summary>
    History,

    /// <summary>书签匹配。</summary>
    Bookmark,

    /// <summary>Omnibox 捷径（omni_box_shortcuts 信号）。</summary>
    Shortcut,

    /// <summary>搜索引擎的在线联想。</summary>
    Search,
}
