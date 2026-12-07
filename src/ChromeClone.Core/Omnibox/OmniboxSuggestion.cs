namespace ChromeClone.Core.Omnibox;

/// <summary>
/// 一条地址栏建议。引擎只产出这种不可变结果，UI 直接绑定；
/// 纯 C# 类型，不含任何 WPF 依赖，便于单测。
/// </summary>
public sealed record OmniboxSuggestion
{
    /// <summary>建议来源分组。</summary>
    public required SuggestionType Type { get; init; }

    /// <summary>查询词与候选字段的匹配方式（空输入 Top 站点为 None）。</summary>
    public required MatchMode Match { get; init; }

    /// <summary>主显示文本（历史/书签为标题，捷径为 Contents，搜索为联想词）。</summary>
    public required string DisplayText { get; init; }

    /// <summary>副显示文本（通常是 URL/描述），可为空。</summary>
    public string? Description { get; init; }

    /// <summary>提交后导航的目标 URL（搜索组为搜索结果页 URL）。</summary>
    public required string DestinationUrl { get; init; }

    /// <summary>Tab 补全时填回地址栏的文本。</summary>
    public required string FillIntoEdit { get; init; }

    /// <summary>引擎计算的总分，仅用于排序与诊断。</summary>
    public required double Score { get; init; }

    /// <summary>关键字前缀触发词（仅捷径可能携带）。</summary>
    public string? Keyword { get; init; }

    /// <summary>是否允许 Delete 键删除（历史/捷径可删，书签/搜索不可删）。</summary>
    public required bool CanDelete { get; init; }

    /// <summary>该目标 URL 是否同时存在于书签库（用于显示书签标记）。</summary>
    public required bool IsBookmarked { get; init; }
}
