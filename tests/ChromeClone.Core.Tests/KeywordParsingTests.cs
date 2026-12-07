using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using Xunit;

namespace ChromeClone.Core.Tests;

public class KeywordParsingTests
{
    private readonly InputClassifier _sut = new(SearchEngine.Bing, KeywordRegistry.CreateDefault());

    [Fact]
    public void Classify_KeywordB_RoutesToBing()
    {
        var result = _sut.Classify("b wpf tutorial");

        Assert.Equal(NavigationKind.Keyword, result.Kind);
        Assert.Equal("b", result.Keyword);
        Assert.Equal("wpf tutorial", result.RawQuery);
        Assert.StartsWith("https://www.bing.com/search?q=", result.Target);
        Assert.Contains(Uri.EscapeDataString("wpf tutorial"), result.Target);
    }

    [Fact]
    public void Classify_KeywordD_RoutesToBaidu_WithChineseQuery()
    {
        // Use the Baidu keyword so the engine difference is observable.
        var result = _sut.Classify("D 混合整数规划");

        Assert.Equal(NavigationKind.Keyword, result.Kind);
        Assert.Equal("d", result.Keyword);
        Assert.Equal("混合整数规划", result.RawQuery);
        Assert.StartsWith("https://www.baidu.com/s?wd=", result.Target);
        Assert.Contains(Uri.EscapeDataString("混合整数规划"), result.Target);
    }

    [Theory]
    [InlineData("b")]      // bare trigger, no query
    [InlineData("b   ")]   // trigger with only whitespace
    public void Classify_BareKeyword_FallsBackToNormalRules(string input)
    {
        var result = _sut.Classify(input);

        Assert.NotEqual(NavigationKind.Keyword, result.Kind);
    }

    [Fact]
    public void Classify_UnknownKeyword_FallsBackToSearch()
    {
        // "z" is not registered; the phrase becomes a normal default-engine search.
        var result = _sut.Classify("z some query");

        Assert.Equal(NavigationKind.Search, result.Kind);
        Assert.Null(result.Keyword);
    }

    [Fact]
    public void Classify_ExplicitScheme_IsNotInterceptedByKeyword()
    {
        // Even though it starts with "b " style token, an explicit scheme must win.
        var result = _sut.Classify("https://b.example.com/path");

        Assert.Equal(NavigationKind.Url, result.Kind);
        Assert.Equal("https://b.example.com/path", result.Target);
    }

    [Fact]
    public void Classify_WithoutKeywordRegistry_PhraseIsPlainSearch()
    {
        var noKeywords = new InputClassifier(SearchEngine.Bing, keywords: null);

        var result = noKeywords.Classify("b wpf tutorial");

        Assert.Equal(NavigationKind.Search, result.Kind);
        Assert.Null(result.Keyword);
    }

    [Fact]
    public void Registry_Default_HasExpectedTriggers()
    {
        var registry = KeywordRegistry.CreateDefault();

        Assert.True(registry.TryResolve("b query", out var bing, out var q1));
        Assert.NotNull(bing);
        Assert.Equal(SearchEngine.Bing.Id, bing!.Engine.Id);
        Assert.Equal("query", q1);

        Assert.True(registry.TryResolve("d 关键词", out var baidu, out var q2));
        Assert.NotNull(baidu);
        Assert.Equal(SearchEngine.Baidu.Id, baidu!.Engine.Id);
        Assert.Equal("关键词", q2);
    }
}
