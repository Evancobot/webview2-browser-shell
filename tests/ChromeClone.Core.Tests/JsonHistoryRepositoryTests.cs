using System.IO;
using ChromeClone.Core.History;
using Xunit;

namespace ChromeClone.Core.Tests;

public class JsonHistoryRepositoryTests : IDisposable
{
    private readonly string _dir;
    private readonly string _file;

    public JsonHistoryRepositoryTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "history.json");
    }

    private HistoryEntry Entry(string url, int visits = 1, int typed = 0, string title = "T")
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
    public void Load_WhenFileMissing_StartsEmpty()
    {
        var sut = new JsonHistoryRepository(_file);
        Assert.Empty(sut.GetAll());
        Assert.False(sut.IsDirty);
    }

    [Fact]
    public void UpsertThenLoad_RoundTripsEntry()
    {
        var sut = new JsonHistoryRepository(_file);
        sut.Upsert(Entry("https://example.com/a", 3, 1, "中文标题"));
        sut.Flush();

        var reloaded = new JsonHistoryRepository(_file);
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("https://example.com/a", entry.Url);
        Assert.Equal(3, entry.VisitCount);
        Assert.Equal(1, entry.TypedCount);
        Assert.Equal("中文标题", entry.Title);
    }

    [Fact]
    public void Flush_UsesAtomicReplace_NoTempFileLeft()
    {
        var sut = new JsonHistoryRepository(_file);
        sut.Upsert(Entry("https://example.com"));
        sut.Flush();

        Assert.True(File.Exists(_file));
        Assert.False(File.Exists(_file + ".tmp"));
    }

    [Fact]
    public void Load_CorruptJson_DoesNotThrow_StartsEmpty()
    {
        File.WriteAllText(_file, "{ broken json");
        var sut = new JsonHistoryRepository(_file);
        Assert.Empty(sut.GetAll());
    }

    [Fact]
    public void Upsert_SameNormalizedUrl_UpdatesInPlace()
    {
        var sut = new JsonHistoryRepository(_file);
        sut.Upsert(Entry("https://Example.com:443/a#frag", 1));
        sut.Upsert(Entry("https://example.com/a", 5));

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal(5, entry.VisitCount);
        Assert.NotNull(sut.Find("https://example.com/a"));
    }

    [Fact]
    public void Delete_RemovesEntry_AndPersistsAcrossReload()
    {
        var sut = new JsonHistoryRepository(_file);
        sut.Upsert(Entry("https://example.com/del"));
        sut.Flush();

        Assert.True(sut.Delete("https://example.com/del"));
        sut.Flush();

        var reloaded = new JsonHistoryRepository(_file);
        Assert.Empty(reloaded.GetAll());
        Assert.False(reloaded.Delete("https://example.com/del"));
    }

    [Fact]
    public void Capacity_EvictsOldestEntries()
    {
        var sut = new JsonHistoryRepository(_file, capacity: 3);
        var baseTime = DateTimeOffset.UtcNow.AddDays(-10);

        for (var i = 0; i < 5; i++)
        {
            var e = Entry($"https://example.com/{i}");
            e.LastVisitTime = baseTime.AddMinutes(i);
            e.CreatedTime = baseTime.AddMinutes(i);
            sut.Upsert(e);
        }

        Assert.Equal(3, sut.GetAll().Count);
        // 最旧的 0、1 被淘汰，2、3、4 保留。
        Assert.Null(sut.Find("https://example.com/0"));
        Assert.Null(sut.Find("https://example.com/1"));
        Assert.NotNull(sut.Find("https://example.com/4"));
    }

    [Fact]
    public void Capacity_HiddenEntriesEvictedFirst()
    {
        var sut = new JsonHistoryRepository(_file, capacity: 2);
        var hidden = Entry("https://example.com/hidden");
        hidden.Hidden = true;
        hidden.LastVisitTime = DateTimeOffset.UtcNow; // 比可见项更新，仍应优先淘汰。
        sut.Upsert(hidden);
        sut.Upsert(Entry("https://example.com/visible-1"));
        sut.Upsert(Entry("https://example.com/visible-2"));

        Assert.Equal(2, sut.GetAll().Count);
        Assert.Null(sut.Find("https://example.com/hidden"));
        Assert.NotNull(sut.Find("https://example.com/visible-1"));
        Assert.NotNull(sut.Find("https://example.com/visible-2"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
