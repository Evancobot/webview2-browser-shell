using System.IO;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Shortcuts;
using Xunit;

namespace ChromeClone.Core.Tests;

public class JsonShortcutRepositoryTests : IDisposable
{
    private readonly string _dir;
    private readonly string _file;

    public JsonShortcutRepositoryTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "shortcuts.json");
    }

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
    public void Load_MissingFile_StartsEmpty()
    {
        Assert.Empty(new JsonShortcutRepository(_file).GetAll());
    }

    [Fact]
    public void UpsertThenLoad_RoundTrips()
    {
        var sut = new JsonShortcutRepository(_file);
        sut.Upsert(Shortcut("exa", "https://example.com", 2));
        sut.Flush();

        var reloaded = new JsonShortcutRepository(_file);
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("exa", entry.Text);
        Assert.Equal(2, entry.NumberOfHits);
        // 归一化会给根路径补尾斜杠。
        Assert.Equal("https://example.com/", entry.Url);
    }

    [Fact]
    public void Find_IsCaseInsensitive()
    {
        var sut = new JsonShortcutRepository(_file);
        sut.Upsert(Shortcut("Exa", "https://example.com", 1));

        Assert.NotNull(sut.Find("exa"));
        Assert.NotNull(sut.Find("EXA"));
    }

    [Fact]
    public void Upsert_SameText_AccumulatesHitsWithoutDuplicating()
    {
        var sut = new JsonShortcutRepository(_file);
        sut.Upsert(Shortcut("exa", "https://example.com", 1));
        var again = Shortcut("exa", "https://example.com", 2);
        sut.Upsert(again);

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal(2, entry.NumberOfHits);
    }

    [Fact]
    public void Load_CorruptJson_DoesNotThrow()
    {
        File.WriteAllText(_file, "{bad");
        Assert.Empty(new JsonShortcutRepository(_file).GetAll());
    }

    [Fact]
    public void Capacity_EvictsOldestAccessed()
    {
        var sut = new JsonShortcutRepository(_file, capacity: 2);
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

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
