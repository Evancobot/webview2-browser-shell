using ChromeClone.Core.Navigation;
using ChromeClone.Core.Shortcuts;
using ChromeClone.Data.Shortcuts;
using Xunit;

namespace ChromeClone.Data.Tests;

public class SqliteShortcutRepositoryTests : SqliteTestBase
{
    private SqliteShortcutRepository CreateSut(int capacity = 1000)
        => new(ConnectionString, capacity);

    private static ShortcutEntry Shortcut(string text, string url, int hits)
        => new()
        {
            Text = text,
            FillIntoEdit = url,
            Url = url,
            Contents = "Title " + text,
            Description = url,
            Transition = PageTransition.Typed | PageTransition.FromAddressBar,
            LastAccessTime = DateTimeOffset.UtcNow,
            NumberOfHits = hits,
        };

    [Fact]
    public void NewDatabase_StartsEmpty_AndIsNotDirty()
    {
        var sut = CreateSut();
        Assert.Empty(sut.GetAll());
        Assert.False(sut.IsDirty);
    }

    [Fact]
    public void UpsertThenReopen_RoundTrips_AndNormalizesUrl()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("exa", "https://example.com", 2));

        var reloaded = CreateSut();
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("exa", entry.Text);
        Assert.Equal(2, entry.NumberOfHits);
        // 归一化会给根路径补尾斜杠。
        Assert.Equal("https://example.com/", entry.Url);
        Assert.Equal(PageTransition.Typed | PageTransition.FromAddressBar, entry.Transition);
    }

    [Fact]
    public void Find_IsCaseInsensitive()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("Exa", "https://example.com", 1));

        Assert.NotNull(sut.Find("exa"));
        Assert.NotNull(sut.Find("EXA"));
    }

    [Fact]
    public void Upsert_SameText_AccumulatesHitsWithoutDuplicating()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("exa", "https://example.com", 1));
        sut.Upsert(Shortcut("exa", "https://example.com", 2));

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal(2, entry.NumberOfHits);
    }

    [Fact]
    public void Upsert_BlankText_IsIgnored()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("   ", "https://example.com", 1));

        Assert.Empty(sut.GetAll());
    }

    [Fact]
    public void Delete_ByText_RemovesEntry()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("exa", "https://example.com", 1));

        Assert.True(sut.Delete("exa"));
        Assert.Empty(sut.GetAll());
        Assert.False(sut.Delete("exa"));
    }

    [Fact]
    public void Capacity_EvictsOldestAccessed()
    {
        var sut = CreateSut(capacity: 2);
        var baseTime = DateTimeOffset.UtcNow.AddDays(-5);

        for (var i = 0; i < 4; i++)
        {
            var s = Shortcut("text" + i, "https://example.com/" + i, 1);
            s.LastAccessTime = baseTime.AddMinutes(i);
            sut.Upsert(s);
        }

        Assert.Equal(2, sut.GetAll().Count);
        Assert.Null(sut.Find("text0"));
        Assert.Null(sut.Find("text1"));
        Assert.NotNull(sut.Find("text3"));
    }

    [Fact]
    public void Flush_IsNoOp_AndNeverDirty()
    {
        var sut = CreateSut();
        sut.Upsert(Shortcut("exa", "https://example.com", 1));

        var ex = Record.Exception(() => sut.Flush());
        Assert.Null(ex);
        Assert.False(sut.IsDirty);
    }
}
