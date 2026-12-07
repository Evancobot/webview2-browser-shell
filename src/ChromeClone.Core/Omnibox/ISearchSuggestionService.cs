namespace ChromeClone.Core.Omnibox;

/// <summary>
/// 搜索引擎在线联想抽象。App 接真实 Bing 实现，单测注入假实现；
/// 实现方必须自己吞掉网络/超时异常并返回空列表，绝不向上抛。
/// </summary>
public interface ISearchSuggestionService
{
    /// <summary>返回给定查询词的在线联想（仅文本，URL 由调用方按默认引擎构造）。</summary>
    Task<IReadOnlyList<string>> GetSuggestionsAsync(string query, CancellationToken cancellationToken);
}
