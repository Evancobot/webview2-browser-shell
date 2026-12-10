namespace ChromeClone.Core.Search;

/// <summary>
/// A search engine definition. <see cref="QueryTemplate"/> contains a
/// <c>{query}</c> placeholder, e.g. <c>https://www.bing.com/search?q={query}</c>.
/// M0 ships two built-ins; user-configurable engines arrive in M4.
/// </summary>
public sealed record SearchEngine(string Id, string DisplayName, string QueryTemplate)
{
    public string BuildUrl(string rawQuery)
    {
        var encoded = Uri.EscapeDataString(rawQuery);
        return QueryTemplate.Replace("{query}", encoded, StringComparison.Ordinal);
    }

    public static SearchEngine Bing { get; } =
        new("bing", "Bing", "https://www.bing.com/search?q={query}");

    public static SearchEngine Baidu { get; } =
        new("baidu", "百度", "https://www.baidu.com/s?wd={query}");

    public static SearchEngine Google { get; } =
        new("google", "Google", "https://www.google.com/search?q={query}");

    public static SearchEngine DuckDuckGo { get; } =
        new("duckduckgo", "DuckDuckGo", "https://duckduckgo.com/?q={query}");

    /// <summary>
    /// 按偏好键 default_search_engine 的小写字典值解析内置引擎；
    /// 未知 id 回退 Bing，保证设置值异常时导航仍可用。
    /// </summary>
    public static SearchEngine FromId(string? id) =>
        (id ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "baidu" => Baidu,
            "google" => Google,
            "duckduckgo" => DuckDuckGo,
            _ => Bing,
        };
}
