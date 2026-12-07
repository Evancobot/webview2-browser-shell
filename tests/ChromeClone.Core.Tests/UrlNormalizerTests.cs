using ChromeClone.Core.Navigation;
using Xunit;

namespace ChromeClone.Core.Tests;

public class UrlNormalizerTests
{
    [Theory]
    [InlineData("http://Example.COM/Path", "http://example.com/Path")]
    [InlineData("HTTPS://WWW.Bing.COM/?q=1", "https://www.bing.com/?q=1")]
    public void Normalize_LowercasesSchemeAndHost_KeepsPathCase(string input, string expected)
    {
        Assert.Equal(expected, UrlNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("http://example.com:80/x", "http://example.com/x")]
    [InlineData("https://example.com:443/x", "https://example.com/x")]
    [InlineData("http://example.com:8080/x", "http://example.com:8080/x")]
    [InlineData("https://example.com:8443/x", "https://example.com:8443/x")]
    public void Normalize_StripsDefaultPorts_KeepsNonDefault(string input, string expected)
    {
        Assert.Equal(expected, UrlNormalizer.Normalize(input));
    }

    [Fact]
    public void Normalize_DropsFragment_KeepsQuery()
    {
        Assert.Equal(
            "https://example.com/page?q=1",
            UrlNormalizer.Normalize("https://example.com/page?q=1#section-2"));
    }

    [Fact]
    public void Normalize_RootPathIsStable()
    {
        Assert.Equal("https://example.com/", UrlNormalizer.Normalize("https://example.com"));
        Assert.Equal("https://example.com/", UrlNormalizer.Normalize("https://example.com/"));
    }

    [Fact]
    public void Normalize_FileUri_LowercasesLocalPath()
    {
        var normalized = UrlNormalizer.Normalize("file:///C:/Users/Me/Docs/Page.html");
        Assert.Equal("file:///c:/users/me/docs/page.html", normalized);
    }

    [Fact]
    public void Normalize_SameLogicalUrl_ProducesSameKey()
    {
        var a = UrlNormalizer.Normalize("https://Example.com:443/a?b=1#frag");
        var b = UrlNormalizer.Normalize("https://example.com/a?b=1");
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("")]
    [InlineData(null)]
    public void Normalize_Blank_ReturnsEmpty(string? input)
    {
        Assert.Equal(string.Empty, UrlNormalizer.Normalize(input));
    }

    [Fact]
    public void TryGetHost_ReturnsLowercaseHost()
    {
        Assert.Equal("www.bing.com", UrlNormalizer.TryGetHost("https://WWW.Bing.com/search?q=x"));
        Assert.Equal("localhost", UrlNormalizer.TryGetHost("http://localhost:5173/index"));
    }

    [Fact]
    public void TryGetHost_FileUri_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, UrlNormalizer.TryGetHost("file:///C:/a.html"));
    }
}
