namespace ChromeClone.Core.Search;

/// <summary>
/// 一条 Omnibox 关键字前缀映射，例如触发词 "d" -> 百度引擎。
/// </summary>
/// <param name="Trigger">地址栏开头的触发词（大小写不敏感匹配）。</param>
/// <param name="Engine">命中后用于构造查询 URL 的搜索引擎。</param>
/// <param name="DisplayName">建议/UI 展示名。</param>
public sealed record KeywordDefinition(string Trigger, SearchEngine Engine, string DisplayName);
