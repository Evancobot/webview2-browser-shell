using ChromeClone.Core.History;
using ChromeClone.Data.History;
using Xunit;

namespace ChromeClone.Data.Tests;

public class SqliteHistoryRepositoryTests : SqliteTestBase
{
    private SqliteHistoryRepository CreateSut(int capacity = 5000)
        => new(ConnectionString, capacity);

    private static HistoryEntry Entry(string url, int visits = 1, int typed = 0, string title = "T")
        => new()
        {
            Url = url,
            Title = title,
            VisitCount = visits,
            TypedCount = typed,
            LastVisitTime = DateTimeOffset.UtcNow,
            CreatedTime = DateTimeOffset.UtcNow,
        };

    [Fact]
    public void NewDatabase_StartsEmpty_AndIsNotDirty()
    {
        var sut = CreateSut();

        Assert.Empty(sut.GetAll());
        Assert.False(sut.IsDirty);
    }

    [Fact]
    public void UpsertThenReopen_RoundTripsEntry()
    {
        var sut = CreateSut();
        sut.Upsert(Entry("https://example.com/a", 3, 1, "中文标题"));

        var reloaded = CreateSut();
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("https://example.com/a", entry.Url);
        Assert.Equal(3, entry.VisitCount);
        Assert.Equal(1, entry.TypedCount);
        Assert.Equal("中文标题", entry.Title);
    }

    [Fact]
    public void Upsert_SameNormalizedUrl_UpdatesInPlace()
    {
        var sut = CreateSut();
        sut.Upsert(Entry("https://Example.com:443/a#frag", 1));
        sut.Upsert(Entry("https://example.com/a", 5));

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal(5, entry.VisitCount);
        Assert.NotNull(sut.Find("https://example.com/a"));
    }

    [Fact]
    public void Upsert_ExistingUrl_PreservesCreatedTime()
    {
        var sut = CreateSut();
        var created = DateTimeOffset.UtcNow.AddDays(-30);
        sut.Upsert(new HistoryEntry
        {
            Url = "https://example.com/p",
            CreatedTime = created,
            LastVisitTime = created,
        });

        sut.Upsert(new HistoryEntry
        {
            Url = "https://example.com/p",
            VisitCount = 9,
            CreatedTime = DateTimeOffset.UtcNow,
            LastVisitTime = DateTimeOffset.UtcNow,
        });

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal(9, entry.VisitCount);
        // Unix 毫秒存储只保留毫秒精度，按毫秒比较（亚毫秒 ticks 会被截断，属预期）。
        Assert.Equal(created.ToUnixTimeMilliseconds(), entry.CreatedTime.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void Delete_RemovesEntry_AndPersistsAcrossReopen()
    {
        var sut = CreateSut();
        sut.Upsert(Entry("https://example.com/del"));

        Assert.True(sut.Delete("https://example.com/del"));

        var reloaded = CreateSut();
        Assert.Empty(reloaded.GetAll());
        Assert.False(reloaded.Delete("https://example.com/del"));
    }

    [Fact]
    public void Find_IncludesHiddenEntries()
    {
        var sut = CreateSut();
        var hidden = Entry("https://example.com/hidden");
        hidden.Hidden = true;
        sut.Upsert(hidden);

        Assert.NotNull(sut.Find("https://example.com/hidden"));
        Assert.True(Assert.Single(sut.GetAll()).Hidden);
    }

    [Fact]
    public void Capacity_EvictsOldestEntries()
    {
        var sut = CreateSut(capacity: 3);
        var baseTime = DateTimeOffset.UtcNow.AddDays(-10);

        for (var i = 0; i < 5; i++)
        {
            var e = Entry($"https://example.com/{i}");
            e.LastVisitTime = baseTime.AddMinutes(i);
            e.CreatedTime = baseTime.AddMinutes(i);
            sut.Upsert(e);
        }

        Assert.Equal(3, sut.GetAll().Count);
        Assert.Null(sut.Find("https://example.com/0"));
        Assert.Null(sut.Find("https://example.com/1"));
        Assert.NotNull(sut.Find("https://example.com/4"));
    }

    [Fact]
    public void Capacity_HiddenEntriesEvictedFirst()
    {
        var sut = CreateSut(capacity: 2);
        var hidden = Entry("https://example.com/hidden");
        hidden.Hidden = true;
        hidden.LastVisitTime = DateTimeOffset.UtcNow;
        sut.Upsert(hidden);
        sut.Upsert(Entry("https://example.com/visible-1"));
        sut.Upsert(Entry("https://example.com/visible-2"));

        Assert.Equal(2, sut.GetAll().Count);
        Assert.Null(sut.Find("https://example.com/hidden"));
        Assert.NotNull(sut.Find("https://example.com/visible-1"));
        Assert.NotNull(sut.Find("https://example.com/visible-2"));
    }

    [Fact]
    public void Flush_IsNoOp_AndNeverDirty()
    {
        var sut = CreateSut();
        sut.Upsert(Entry("https://example.com"));

        var ex = Record.Exception(() => sut.Flush());
        Assert.Null(ex);
        Assert.False(sut.IsDirty);
    }
}
