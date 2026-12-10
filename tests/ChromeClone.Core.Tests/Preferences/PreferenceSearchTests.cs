using ChromeClone.Core.Preferences;
using Xunit;

namespace ChromeClone.Core.Tests.Preferences;

/// <summary>设置搜索的中文/英文匹配、面板归属与确定性顺序测试。</summary>
public class PreferenceSearchTests
{
    [Fact]
    public void EmptyQuery_ReturnsAllKeysInCatalogOrder()
    {
        var hits = PreferenceSearch.Search(null);
        Assert.Equal(PreferenceCatalog.All.Count, hits.Count);
        Assert.Equal(PreferenceCatalog.All[0].Name, hits[0].Key.Name);
    }

    [Fact]
    public void BlankQuery_ReturnsAllKeys()
    {
        var hits = PreferenceSearch.Search("   ");
        Assert.Equal(PreferenceCatalog.All.Count, hits.Count);
    }

    [Theory]
    [InlineData("主题")]
    [InlineData("深色")]
    [InlineData("theme")]
    [InlineData("THEME")]
    public void Search_ThemeKeyword_HitsThemeKey(string term)
    {
        var hits = PreferenceSearch.Search(term);
        Assert.Contains(hits, h => h.Key.Name == PreferenceNames.Theme);
        Assert.All(hits, h => Assert.Equal(h.Key.Panel, h.Panel));
    }

    [Theory]
    [InlineData("搜索引擎")]
    [InlineData("search")]
    [InlineData("engine")]
    public void Search_EngineKeyword_HitsDefaultSearchEngine(string term)
    {
        var hits = PreferenceSearch.Search(term);
        Assert.Contains(hits, h => h.Key.Name == PreferenceNames.DefaultSearchEngine);
        Assert.All(
            hits.Where(h => h.Key.Name == PreferenceNames.DefaultSearchEngine),
            h => Assert.Equal(PreferencePanel.Search, h.Panel));
    }

    [Fact]
    public void Search_DownloadKeyword_IncludesDownloadDirectory()
    {
        // “下载”主要命中下载面板；隐私面板的“清除浏览数据”因关键词“清理/清除”
        // 也可能命中，故这里只断言下载目录被命中，不强求所有命中同属一个面板。
        var hits = PreferenceSearch.Search("下载");
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Key.Name == PreferenceNames.DownloadDirectory);
        Assert.Contains(hits, h => h.Panel == PreferencePanel.Downloads);
    }

    [Fact]
    public void Search_EnglishTokenCookie_FindsPrivacyCookieKey()
    {
        var hits = PreferenceSearch.Search("cookie");
        Assert.Contains(hits, h => h.Key.Name == PreferenceNames.BlockThirdPartyCookies);
        Assert.All(hits, h => Assert.Equal(PreferencePanel.Privacy, h.Panel));
    }

    [Fact]
    public void Search_ByDottedKeyName_Works()
    {
        var hits = PreferenceSearch.Search("privacy.telemetry");
        Assert.Contains(hits, h => h.Key.Name == PreferenceNames.TelemetryEnabled);
    }

    [Fact]
    public void Search_NoMatch_ReturnsEmpty()
    {
        var hits = PreferenceSearch.Search("zzz-nonexistent-term-qqq");
        Assert.Empty(hits);
        Assert.Empty(PreferenceSearch.SearchPanels("zzz-nonexistent-term-qqq"));
    }

    [Fact]
    public void SearchPanels_ReturnsDistinctPanelsForQuery()
    {
        // “主页”同时出现在外观（主页按钮）与启动（主页网址）面板。
        var panels = PreferenceSearch.SearchPanels("主页");
        Assert.Contains(PreferencePanel.Appearance, panels);
        Assert.Contains(PreferencePanel.Startup, panels);
        Assert.Equal(panels.Count, panels.Distinct().Count());
    }

    [Fact]
    public void Search_IsSubstringAndCaseInsensitive()
    {
        // 部分子串也应命中，验证 Contains 而非整词匹配。
        var hits = PreferenceSearch.Search("PASS"); // 命中 password.* 关键词
        Assert.All(hits, h => Assert.Equal(PreferencePanel.Passwords, h.Panel));
        Assert.NotEmpty(hits);
    }
}
