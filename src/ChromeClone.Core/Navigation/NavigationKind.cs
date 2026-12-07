namespace ChromeClone.Core.Navigation;

/// <summary>
/// What the omnibox input resolved to: a direct URL, a search-engine query URL,
/// or a keyword-prefixed query routed to a specific engine.
/// </summary>
public enum NavigationKind
{
    Url,
    Search,
    Keyword,
}
