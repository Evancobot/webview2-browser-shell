namespace ChromeClone.Core.Navigation;

/// <summary>
/// Result of classifying omnibox text. <see cref="Target"/> is always a fully
/// qualified URL ready to hand to the engine.
/// </summary>
public sealed record NavigationRequest(NavigationKind Kind, string Target)
{
    /// <summary>关键字前缀命中时的触发词（如 "b"）；否则为 null。</summary>
    public string? Keyword { get; init; }

    /// <summary>关键字/搜索模式下的原始查询词（未转义）；URL 直导航时为 null。</summary>
    public string? RawQuery { get; init; }

    public static NavigationRequest ForUrl(string url) => new(NavigationKind.Url, url);

    public static NavigationRequest ForSearch(string queryUrl) => new(NavigationKind.Search, queryUrl);

    public static NavigationRequest ForKeyword(string queryUrl, string keyword, string rawQuery)
        => new(NavigationKind.Keyword, queryUrl)
        {
            Keyword = keyword,
            RawQuery = rawQuery,
        };
}
