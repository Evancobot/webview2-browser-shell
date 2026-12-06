using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using Xunit;

namespace ChromeClone.Core.Tests;

public class InputClassifierTests
{
    private readonly InputClassifier _sut = new(SearchEngine.Bing);

    [Theory]
    // Bare domains navigate directly over http.
    [InlineData("baidu.com", NavigationKind.Url, "http://baidu.com")]
    [InlineData("www.bing.com", NavigationKind.Url, "http://www.bing.com")]
    [InlineData("example.com/path?q=1#frag", NavigationKind.Url, "http://example.com/path?q=1#frag")]
    [InlineData("https://developer.chrome.com/docs", NavigationKind.Url, "https://developer.chrome.com/docs")]
    [InlineData("http://localhost:5173/index", NavigationKind.Url, "http://localhost:5173/index")]
    [InlineData("192.168.1.1:8080", NavigationKind.Url, "http://192.168.1.1:8080")]
    public void Classify_UrlLikeInput_NavigatesDirectly(string input, NavigationKind kind, string expected)
    {
        var result = _sut.Classify(input);
        Assert.Equal(kind, result.Kind);
        Assert.Equal(expected, result.Target);
    }

    [Theory]
    // Free text, including the DoD Chinese phrase, becomes a Bing query URL.
    [InlineData("船舶 混合整数规划")]
    [InlineData("how to learn wpf")]
    [InlineData("some phrase")]
    public void Classify_FreeText_BecomesBingSearch(string input)
    {
        var result = _sut.Classify(input);
        Assert.Equal(NavigationKind.Search, result.Kind);
        Assert.StartsWith("https://www.bing.com/search?q=", result.Target);
        Assert.Contains(Uri.EscapeDataString(input), result.Target);
    }

    [Fact]
    public void Classify_ChinesePhrase_MatchesDoD()
    {
        // Exact M0 DoD example: "船舶 混合整数规划" must go to search, not a URL.
        var result = _sut.Classify("船舶 混合整数规划");
        Assert.Equal(NavigationKind.Search, result.Kind);
        Assert.Equal("https://www.bing.com/search?q=" + Uri.EscapeDataString("船舶 混合整数规划"), result.Target);
    }

    [Fact]
    public void Classify_SingleUnknownWord_IsSearchNotDomain()
    {
        // No dot => not a domain.
        var result = _sut.Classify("intranet");
        Assert.Equal(NavigationKind.Search, result.Kind);
    }

    [Fact]
    public void Classify_NumericTldSuffix_IsSearch()
    {
        // "foo.123" has no alpha TLD, so it must not be treated as a host.
        var result = _sut.Classify("foo.123");
        Assert.Equal(NavigationKind.Search, result.Kind);
    }

    [Fact]
    public void Classify_LocalWindowsPath_BecomesFileUri()
    {
        var result = _sut.Classify(@"C:\Users\me\Documents\page.html");
        Assert.Equal(NavigationKind.Url, result.Kind);
        Assert.StartsWith("file:///", result.Target);
    }

    [Fact]
    public void Classify_DangerousScheme_FallsBackToSearch()
    {
        // Unknown/executable schemes must never be navigated directly.
        var result = _sut.Classify("javascript:alert(1)");
        Assert.Equal(NavigationKind.Search, result.Kind);
    }

    [Fact]
    public void Classify_EmptyInput_DoesNotThrow()
    {
        var result = _sut.Classify("   ");
        Assert.Equal(NavigationKind.Search, result.Kind);
    }
}
