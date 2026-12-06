using System.IO;
using ChromeClone.Core.Session;
using ChromeClone.Core.Tabs;
using Xunit;

namespace ChromeClone.Core.Tests;

public class SessionStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly string _file;

    public SessionStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "snapshot.json");
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsNull()
    {
        var sut = new SessionStore(_file);
        Assert.Null(sut.Load());
    }

    [Fact]
    public void SaveThenLoad_RoundTripsTabsAndFlags()
    {
        var sut = new SessionStore(_file);
        var snapshot = new SessionSnapshot
        {
            LastExitClean = false,
            ActiveTabIndex = 1,
            Tabs =
            {
                new TabSnapshot { Url = "https://a.example", Title = "A", IsNewTab = false },
                new TabSnapshot { Url = "", Title = "新标签页", IsNewTab = true },
            },
            RecentlyClosed =
            {
                new ClosedTabEntrySnapshot { Title = "C", Url = "https://c.example", ClosedAt = DateTimeOffset.UtcNow },
            },
        };

        sut.Save(snapshot);
        var loaded = sut.Load();

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Tabs.Count);
        Assert.Equal("https://a.example", loaded.Tabs[0].Url);
        Assert.True(loaded.Tabs[1].IsNewTab);
        Assert.Equal(1, loaded.ActiveTabIndex);
        Assert.False(loaded.LastExitClean);
        Assert.Single(loaded.RecentlyClosed);
        Assert.Equal("https://c.example", loaded.RecentlyClosed[0].Url);
    }

    [Fact]
    public void Save_UsesAtomicReplace_NoTempFileLeftBehind()
    {
        var sut = new SessionStore(_file);
        sut.Save(new SessionSnapshot { Tabs = { new TabSnapshot { Url = "https://x.example" } } });

        Assert.True(File.Exists(_file));
        Assert.False(File.Exists(_file + ".tmp"));
    }

    [Fact]
    public void Load_CorruptJson_ReturnsNullInsteadOfThrowing()
    {
        File.WriteAllText(_file, "{ this is not valid json ");
        var sut = new SessionStore(_file);
        Assert.Null(sut.Load());
    }

    [Fact]
    public void Load_EmptyTabs_ReturnsNull()
    {
        var sut = new SessionStore(_file);
        sut.Save(new SessionSnapshot());
        Assert.Null(sut.Load());
    }

    [Fact]
    public void MarkClean_FlipsFlagAndPreservesTabs()
    {
        var sut = new SessionStore(_file);
        sut.Save(new SessionSnapshot
        {
            LastExitClean = false,
            Tabs = { new TabSnapshot { Url = "https://keep.example" } },
        });

        sut.MarkClean();

        var loaded = sut.Load();
        Assert.True(loaded!.LastExitClean);
        Assert.Equal("https://keep.example", loaded.Tabs[0].Url);
    }

    [Fact]
    public void ClosedTabMapping_RoundTrips()
    {
        var entry = new ClosedTabEntry("T", "https://e.example", DateTimeOffset.UtcNow);
        var snap = SessionStore.ToSnapshot(entry);
        var back = SessionStore.FromSnapshot(snap);

        Assert.Equal(entry.Title, back.Title);
        Assert.Equal(entry.Url, back.Url);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
