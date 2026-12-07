namespace ChromeClone.Core.Omnibox;

/// <summary>
/// 一次 Omnibox 查询的结果包装。<see cref="Query"/> 回显产生该结果时的输入原文，
/// UI 应用异步结果前必须核对它仍等于地址栏当前文本，防止过期响应覆盖新输入。
/// </summary>
public sealed record OmniboxResult(string Query, IReadOnlyList<OmniboxSuggestion> Suggestions)
{
    /// <summary>无任何建议时的空结果（Query 仍如实回显）。</summary>
    public static OmniboxResult Empty(string query) => new(query, Array.Empty<OmniboxSuggestion>());
}
