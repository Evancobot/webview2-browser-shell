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
}
