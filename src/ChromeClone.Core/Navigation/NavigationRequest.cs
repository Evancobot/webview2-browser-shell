namespace ChromeClone.Core.Navigation;

/// <summary>
/// Result of classifying omnibox text. <see cref="Target"/> is always a fully
/// qualified URL ready to hand to the engine.
/// </summary>
public sealed record NavigationRequest(NavigationKind Kind, string Target)
{
    public static NavigationRequest ForUrl(string url) => new(NavigationKind.Url, url);

    public static NavigationRequest ForSearch(string queryUrl) => new(NavigationKind.Search, queryUrl);
}
