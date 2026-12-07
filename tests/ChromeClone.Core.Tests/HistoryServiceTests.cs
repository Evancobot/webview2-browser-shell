using System.IO;
using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using Xunit;

namespace ChromeClone.Core.Tests;

public class HistoryServiceTests : IDisposable
{
    private readonly string _dir;
    private readonly string _file;
    private readonly DateTimeOffset _fixedNow = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    public HistoryServiceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "history.json");
    }

    private HistoryService CreateService()
        => new(new JsonHistoryRepository(_file), () => _fixedNow);

    [Fact]
    public void RecordVisit_NewUrl_CreatesEntryWithCountOne()
    {
        var sut = CreateService();

        var entry = sut.RecordVisit("https://example.com/page", "Example", PageTransition.Link);

        Assert.NotNull(entry);
        Assert.Equal(1, entry!.VisitCount);
        Assert.Equal(0, entry.TypedCount);
        Assert.Equal(_fixedNow, entry.LastVisitTime);
    }

    [Fact]
    public void RecordVisit_RepeatedUrl_IncrementsVisitCount()
    {
        var sut = CreateService();

        sut.RecordVisit("https://example.com", "T", PageTransition.Link);
        sut.RecordVisit("https://example.com", "T", PageTransition.Link);
        sut.RecordVisit("https://example.com", "T", PageTransition.Link);

        var entry = sut.GetAll().Single();
        Assert.Equal(3, entry.VisitCount);
    }

    [Fact]
    public void RecordVisit_TypedFromAddressBar_IncrementsTypedCount()
    {
        var sut = CreateService();

        sut.RecordVisit("https://example.com", "T", PageTransition.Typed | PageTransition.FromAddressBar);
        sut.RecordVisit("https://example.com", "T", PageTransition.Link);

        var entry = sut.GetAll().Single();
        Assert.Equal(2, entry.VisitCount);
        Assert.Equal(1, entry.TypedCount);
    }

    [Fact]
    public void RecordVisit_Reload_DoesNotInflateVisitCount()
    {
        var sut = CreateService();
        sut.RecordVisit("https://example.com", "T", PageTransition.Link);

        sut.RecordVisit("https://example.com", "T", PageTransition.Reload);

        var entry = sut.GetAll().Single();
        Assert.Equal(1, entry.VisitCount);
    }

    [Fact]
    public void RecordVisit_ForwardBack_DoesNotInflateVisitCount()
    {
        var sut = CreateService();
        sut.RecordVisit("https://example.com", "T", PageTransition.Link);

        sut.RecordVisit("https://example.com", "T", PageTransition.Link | PageTransition.ForwardBack);

        Assert.Equal(1, sut.GetAll().Single().VisitCount);
    }

    [Fact]
    public void RecordVisit_NewTabVirtualHost_IsIgnored()
    {
        var sut = CreateService();

        var result = sut.RecordVisit("chromeclone://newtab/", "New Tab", PageTransition.Typed);

        Assert.Null(result);
        Assert.Empty(sut.GetAll());
    }

    [Theory]
    [InlineData("ftp://example.com/file")]
    [InlineData("about:blank")]
    public void RecordVisit_NonHttpSchemes_AreIgnored(string url)
    {
        var sut = CreateService();
        Assert.Null(sut.RecordVisit(url, "T", PageTransition.Link));
        Assert.Empty(sut.GetAll());
    }

    [Fact]
    public void RecordVisit_FileScheme_IsRecorded()
    {
        var sut = CreateService();
        var entry = sut.RecordVisit("file:///C:/docs/a.html", "Local", PageTransition.Typed);
        Assert.NotNull(entry);
        Assert.Single(sut.GetAll());
    }

    [Fact]
    public void RecordVisit_NormalizesUrl_ForDedup()
    {
        var sut = CreateService();

        sut.RecordVisit("https://Example.com:443/a#frag", "T", PageTransition.Link);
        sut.RecordVisit("https://example.com/a", "T", PageTransition.Link);

        Assert.Single(sut.GetAll());
        Assert.Equal(2, sut.GetAll()[0].VisitCount);
    }

    [Fact]
    public void Delete_RemovesEntry()
    {
        var sut = CreateService();
        sut.RecordVisit("https://example.com/del", "T", PageTransition.Link);

        Assert.True(sut.Delete("https://example.com/del"));
        Assert.Empty(sut.GetAll());
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
