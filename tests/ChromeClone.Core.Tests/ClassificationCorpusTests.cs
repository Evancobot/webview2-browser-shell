using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using Xunit;

namespace ChromeClone.Core.Tests;

/// <summary>
/// DoD#1：100 条黄金语料数据驱动测试，覆盖 URL/搜索/中文/带端口/IP/file:///关键字前缀。
/// 每条只断言可客观判定的信号（Kind + 目标前缀/精确目标），目标是 100% 正确（95% 是下限）。
/// 配额：完整URL 15 / 裸域名+端口+路径 20 / IP+localhost 12 / file+本地路径 13 /
/// 英文搜索 15 / 中文 15 / 关键字前缀 10。
/// </summary>
public class ClassificationCorpusTests
{
    private const string BingPrefix = "https://www.bing.com/search?q=";
    private const string BaiduPrefix = "https://www.baidu.com/s?wd=";

    private readonly InputClassifier _sut = new(SearchEngine.Bing, KeywordRegistry.CreateDefault());

    public static IEnumerable<object[]> Corpus()
    {
        var rows = new (string Input, NavigationKind Kind, string ExpectedPrefix)[]
        {
            // —— 15 条完整 URL（显式 scheme，全部直导航；分类器保留原文不补尾斜杠）——
            ("https://www.google.com", NavigationKind.Url, "https://www.google.com"),
            ("http://example.com", NavigationKind.Url, "http://example.com"),
            ("https://developer.chrome.com/docs", NavigationKind.Url, "https://developer.chrome.com/docs"),
            ("https://www.bing.com/search?q=wpf", NavigationKind.Url, "https://www.bing.com/search?q=wpf"),
            ("http://localhost:5173/index", NavigationKind.Url, "http://localhost:5173/index"),
            ("https://github.com/dotnet/runtime", NavigationKind.Url, "https://github.com/dotnet/runtime"),
            ("http://192.168.1.1:8080/admin", NavigationKind.Url, "http://192.168.1.1:8080/admin"),
            ("https://example.com:8443/api/v1/users?id=2", NavigationKind.Url, "https://example.com:8443/api"),
            ("ftp://files.example.com/pub/data.zip", NavigationKind.Url, "ftp://files.example.com/pub"),
            ("https://news.site.example.org/a/b/c?x=1&y=2", NavigationKind.Url, "https://news.site.example.org/a"),
            ("http://my-host.internal:9000", NavigationKind.Url, "http://my-host.internal:9000"),
            ("https://en.wikipedia.org/wiki/WebView2", NavigationKind.Url, "https://en.wikipedia.org/wiki"),
            ("http://test.example.net/page#section", NavigationKind.Url, "http://test.example.net/page"),
            ("https://shop.example.co.uk/items/123", NavigationKind.Url, "https://shop.example.co.uk/items"),
            ("file:///C:/Users/me/Documents/page.html", NavigationKind.Url, "file:///"),

            // —— 20 条裸域名 + 端口 + 路径（补 http:// 直导航，原文不补尾斜杠）——
            ("baidu.com", NavigationKind.Url, "http://baidu.com"),
            ("www.bing.com", NavigationKind.Url, "http://www.bing.com"),
            ("example.com/path?q=1#frag", NavigationKind.Url, "http://example.com/path"),
            ("github.com", NavigationKind.Url, "http://github.com"),
            ("localhost:3000", NavigationKind.Url, "http://localhost:3000"),
            ("example.com:8080", NavigationKind.Url, "http://example.com:8080"),
            ("my-site.example.org/docs/guide", NavigationKind.Url, "http://my-site.example.org/docs"),
            ("api.service.io/v2/endpoint", NavigationKind.Url, "http://api.service.io/v2"),
            ("news.cn", NavigationKind.Url, "http://news.cn"),
            ("sub.domain.example.com/a/b", NavigationKind.Url, "http://sub.domain.example.com/a"),
            ("portal.corp:443/login", NavigationKind.Url, "http://portal.corp:443/login"),
            ("docs.microsoft.com/", NavigationKind.Url, "http://docs.microsoft.com/"),
            ("app.example.io:9090/health", NavigationKind.Url, "http://app.example.io:9090/health"),
            ("www.example.com?search=dotnet", NavigationKind.Url, "http://www.example.com?search"),
            ("localhost/home", NavigationKind.Url, "http://localhost/home"),
            ("intranet.company.local", NavigationKind.Url, "http://intranet.company.local"),
            ("a.b.c.example.com", NavigationKind.Url, "http://a.b.c.example.com"),
            ("example.com:443/secure", NavigationKind.Url, "http://example.com:443/secure"),
            ("cdn.assets.example.net/static/main.js", NavigationKind.Url, "http://cdn.assets.example.net/static"),
            ("dashboard.app:8000", NavigationKind.Url, "http://dashboard.app:8000"),

            // —— 12 条 IP + localhost ——
            ("192.168.1.1", NavigationKind.Url, "http://192.168.1.1"),
            ("10.0.0.1:8080", NavigationKind.Url, "http://10.0.0.1:8080"),
            ("127.0.0.1", NavigationKind.Url, "http://127.0.0.1"),
            ("172.16.254.1/admin", NavigationKind.Url, "http://172.16.254.1/admin"),
            ("8.8.8.8", NavigationKind.Url, "http://8.8.8.8"),
            ("192.168.0.100:3000/dashboard", NavigationKind.Url, "http://192.168.0.100:3000/dashboard"),
            ("255.255.255.0", NavigationKind.Url, "http://255.255.255.0"),
            ("0.0.0.0", NavigationKind.Url, "http://0.0.0.0"),
            ("localhost", NavigationKind.Url, "http://localhost"),
            ("localhost:5173/index", NavigationKind.Url, "http://localhost:5173/index"),
            ("127.0.0.1:6379", NavigationKind.Url, "http://127.0.0.1:6379"),
            ("169.254.169.254/latest/meta-data", NavigationKind.Url, "http://169.254.169.254/latest"),

            // —— 13 条 file:// 与本地路径 ——
            (@"C:\Users\me\Documents\page.html", NavigationKind.Url, "file:///"),
            (@"D:\projects\chrome\readme.md", NavigationKind.Url, "file:///"),
            (@"C:/Users/me/Docs/Page.html", NavigationKind.Url, "file:///"),
            ("file:///C:/Users/me/Documents/page.html", NavigationKind.Url, "file:///C:/Users/me/Documents/page.html"),
            (@"E:\data\report 2026.xlsx", NavigationKind.Url, "file:///"),
            (@"C:\Windows\System32\drivers\etc\hosts", NavigationKind.Url, "file:///"),
            (@"D:/docs/a.html", NavigationKind.Url, "file:///"),
            (@"C:\", NavigationKind.Url, "file:///"),
            ("file:///D:/shared/notes.txt", NavigationKind.Url, "file:///D:/shared/notes.txt"),
            (@"C:\Users\user name\file with spaces.pdf", NavigationKind.Url, "file:///"),
            (@"F:\backup\db.sqlite", NavigationKind.Url, "file:///"),
            (@"d:/docs", NavigationKind.Url, "file:///"),
            ("file:///c:/lowercase/path.htm", NavigationKind.Url, "file:///c:/lowercase/path.htm"),

            // —— 15 条英文搜索（含空白/无点单 token/数字 TLD/下划线等）——
            ("how to learn wpf", NavigationKind.Search, BingPrefix),
            ("some phrase", NavigationKind.Search, BingPrefix),
            ("wpf tutorial", NavigationKind.Search, BingPrefix),
            ("dotnet best practices", NavigationKind.Search, BingPrefix),
            ("foo bar baz", NavigationKind.Search, BingPrefix),
            ("foo.123", NavigationKind.Search, BingPrefix),
            ("intranet", NavigationKind.Search, BingPrefix),
            ("weather today", NavigationKind.Search, BingPrefix),
            ("javascript alert(1)", NavigationKind.Search, BingPrefix),
            ("c sharp programming", NavigationKind.Search, BingPrefix),
            ("hello_world", NavigationKind.Search, BingPrefix),
            ("foo bar 123", NavigationKind.Search, BingPrefix),
            ("what is webview2", NavigationKind.Search, BingPrefix),
            ("a b c d", NavigationKind.Search, BingPrefix),
            ("localhost 8080 config", NavigationKind.Search, BingPrefix),

            // —— 15 条中文（含 DoD 原例、技术词、单字、含中文路径的搜索）——
            ("船舶 混合整数规划", NavigationKind.Search, BingPrefix),
            ("人工智能 前沿", NavigationKind.Search, BingPrefix),
            ("机器学习教程", NavigationKind.Search, BingPrefix),
            ("如何 学习 WPF", NavigationKind.Search, BingPrefix),
            ("天气预报", NavigationKind.Search, BingPrefix),
            ("北京 旅游 攻略", NavigationKind.Search, BingPrefix),
            ("浏览器 开发", NavigationKind.Search, BingPrefix),
            ("算法与数据结构", NavigationKind.Search, BingPrefix),
            ("中文 搜索 测试", NavigationKind.Search, BingPrefix),
            ("深度学习", NavigationKind.Search, BingPrefix),
            ("https://example.com/中文路径", NavigationKind.Url, "https://example.com/"),
            ("地址栏 智能提示", NavigationKind.Search, BingPrefix),
            ("混合整数规划", NavigationKind.Search, BingPrefix),
            ("船舶设计", NavigationKind.Search, BingPrefix),
            ("d 混合整数规划 教程", NavigationKind.Keyword, BaiduPrefix),

            // —— 10 条关键字前缀（b→Bing，d→Baidu）——
            ("b wpf tutorial", NavigationKind.Keyword, BingPrefix),
            ("B WebView2 guide", NavigationKind.Keyword, BingPrefix),
            ("d 关键词", NavigationKind.Keyword, BaiduPrefix),
            ("D 混合整数规划", NavigationKind.Keyword, BaiduPrefix),
            ("b machine learning", NavigationKind.Keyword, BingPrefix),
            ("d  百度 搜索", NavigationKind.Keyword, BaiduPrefix),
            ("b dotnet 8 release", NavigationKind.Keyword, BingPrefix),
            ("b", NavigationKind.Search, BingPrefix),
            ("z unknown keyword", NavigationKind.Search, BingPrefix),
            ("https://b.example.com/path", NavigationKind.Url, "https://b.example.com/path"),
        };

        Assert.Equal(100, rows.Length); // 配额守卫：语料必须恰好 100 条
        foreach (var (input, kind, prefix) in rows)
        {
            yield return new object[] { input, kind, prefix };
        }
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void Classify_GoldenCorpus_MatchesExpectation(string input, NavigationKind expectedKind, string expectedPrefix)
    {
        var result = _sut.Classify(input);

        Assert.True(
            result.Kind == expectedKind && result.Target.StartsWith(expectedPrefix, StringComparison.Ordinal),
            $"语料分类错误：输入 \"{input}\"，期望 {expectedKind} 且前缀 \"{expectedPrefix}\"，" +
            $"实际 {result.Kind} -> \"{result.Target}\"");
    }
}
