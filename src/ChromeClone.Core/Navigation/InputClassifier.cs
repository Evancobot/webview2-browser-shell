using System.Text.RegularExpressions;
using ChromeClone.Core.Search;

namespace ChromeClone.Core.Navigation;

/// <summary>
/// Resolves raw omnibox text into either a directly navigable URL or a
/// search-engine query URL. Rules mirror Chromium's "what looks like a URL"
/// heuristics at the M0 level (full transition-bit ranking arrives in M2).
/// </summary>
public sealed partial class InputClassifier
{
    private static readonly HashSet<string> NavigableSchemes =
        new(StringComparer.OrdinalIgnoreCase) { "http", "https", "file", "ftp", "about" };

    // Label boundaries use ASCII letters/digits/hyphen; the TLD is additionally
    // required to be letters so "foo.123" never counts as a domain.
    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)*$")]
    private static partial Regex DomainLikeRegex();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*://")]
    private static partial Regex SchemeRegex();

    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex WindowsDriveRegex();

    [GeneratedRegex(@"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}(?::\d+)?(?:[/?#].*)?$")]
    private static partial Regex Ipv4Regex();

    public SearchEngine DefaultEngine { get; private set; }

    private readonly KeywordRegistry? _keywords;

    public InputClassifier(SearchEngine? defaultEngine = null, KeywordRegistry? keywords = null)
    {
        DefaultEngine = defaultEngine ?? SearchEngine.Bing;
        _keywords = keywords;
    }

    /// <summary>
    /// 运行时替换默认搜索引擎（偏好变更时调用）。
    /// </summary>
    public void UpdateDefaultEngine(SearchEngine engine)
    {
        DefaultEngine = engine ?? throw new ArgumentNullException(nameof(engine));
    }

    public NavigationRequest Classify(string rawInput)
    {
        var input = (rawInput ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            return NavigationRequest.ForSearch(DefaultEngine.BuildUrl(string.Empty));
        }

        // 1. Explicit scheme. Only known navigable schemes go direct; unknown
        //    schemes (e.g. "javascript:", "vbscript:") fall back to search.
        var schemeMatch = SchemeRegex().Match(input);
        if (schemeMatch.Success)
        {
            var scheme = input[..(schemeMatch.Length - 3)];
            return NavigableSchemes.Contains(scheme)
                ? NavigationRequest.ForUrl(input)
                : Search(input);
        }

        // 2. Windows local file path, e.g. C:\Users\me or D:/docs/a.html.
        if (WindowsDriveRegex().IsMatch(input))
        {
            return NavigationRequest.ForUrl(new Uri(input).AbsoluteUri);
        }

        // 3. Keyword prefix, e.g. "b 关键词" -> Bing, "d 关键词" -> Baidu.
        //    Must run before the whitespace->search rule below, otherwise the
        //    embedded space always wins. Explicit-scheme inputs never reach here.
        if (_keywords is not null
            && _keywords.TryResolve(input, out var keywordDef, out var keywordQuery)
            && keywordDef is not null)
        {
            return NavigationRequest.ForKeyword(
                keywordDef.Engine.BuildUrl(keywordQuery),
                keywordDef.Trigger,
                keywordQuery);
        }

        // 4. Anything containing whitespace cannot be a URL -> search. This also
        //    covers the DoD case "船舶 混合整数规划".
        if (input.Contains(' ') || input.Contains('\t'))
        {
            return Search(input);
        }

        // 5. Localhost, with optional port/path.
        if (input.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) &&
            (input.Length == 9 || input[9] is ':' or '/'))
        {
            return NavigationRequest.ForUrl("http://" + input);
        }

        // 6. IPv4 literal, with optional port/path.
        if (Ipv4Regex().IsMatch(input))
        {
            return NavigationRequest.ForUrl("http://" + input);
        }

        // 7. Domain-like host. Strip any path/query/port first, then require an
        //    alpha TLD. "baidu.com" -> navigate; "some phrase" -> search.
        var hostEnd = input.IndexOfAny(new[] { '/', '?', '#' });
        var authority = hostEnd >= 0 ? input[..hostEnd] : input;
        var host = authority.Split(':')[0];

        if (DomainLikeRegex().IsMatch(host) && LooksLikeRegistrableDomain(host))
        {
            return NavigationRequest.ForUrl("http://" + input);
        }

        // 8. Everything else is a search query.
        return Search(input);
    }

    private NavigationRequest Search(string query) =>
        NavigationRequest.ForSearch(DefaultEngine.BuildUrl(query));

    private static bool LooksLikeRegistrableDomain(string host)
    {
        var lastDot = host.LastIndexOf('.');
        if (lastDot < 0 || lastDot == host.Length - 1)
        {
            return false;
        }

        var tld = host[(lastDot + 1)..];
        return tld.Length >= 2 && tld.All(char.IsLetter);
    }
}
