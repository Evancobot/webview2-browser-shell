using System.IO;
using ChromeClone.Core.Bookmarks;
using Xunit;

namespace ChromeClone.Core.Tests;

public class JsonBookmarkRepositoryTests : IDisposable
{
    private readonly string _dir;
    private readonly string _file;

    public JsonBookmarkRepositoryTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "bookmarks.json");
    }

    private static BookmarkEntry Mark(string url, string title, string? id = null)
        => new()
        {
            Id = id ?? Guid.NewGuid().ToString("N"),
            Url = url,
            Title = title,
            CreatedTime = DateTimeOffset.UtcNow,
        };

    [Fact]
    public void Load_MissingFile_StartsEmpty()
    {
        Assert.Empty(new JsonBookmarkRepository(_file).GetAll());
    }

    [Fact]
    public void UpsertThenLoad_RoundTrips()
    {
        var sut = new JsonBookmarkRepository(_file);
        sut.Upsert(Mark("https://www.bing.com/", "Bing"));
        sut.Flush();

        var reloaded = new JsonBookmarkRepository(_file);
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("Bing", entry.Title);
        Assert.False(string.IsNullOrWhiteSpace(entry.Id));
    }

    [Fact]
    public void Upsert_SameUrl_DeduplicatesAndUpdatesTitle()
    {
        var sut = new JsonBookmarkRepository(_file);
        sut.Upsert(Mark("https://Example.com:443/", "Old"));
        sut.Upsert(Mark("https://example.com/", "New"));

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal("New", entry.Title);
        Assert.True(sut.Exists("https://example.com/"));
    }

    [Fact]
    public void Load_CorruptJson_DoesNotThrow()
    {
        File.WriteAllText(_file, "not json {");
        Assert.Empty(new JsonBookmarkRepository(_file).GetAll());
    }

    [Fact]
    public void Delete_ById_RemovesAndPersists()
    {
        var sut = new JsonBookmarkRepository(_file);
        var mark = Mark("https://example.com", "T");
        sut.Upsert(mark);
        sut.Flush();

        Assert.True(sut.Delete(mark.Id));
        sut.Flush();

        Assert.Empty(new JsonBookmarkRepository(_file).GetAll());
    }

    [Fact]
    public void Seeder_ProducesNonEmptyBookmarks_WithValidUrls()
    {
        var seeds = BookmarkSeeder.CreateDefaults();

        Assert.NotEmpty(seeds);
        Assert.All(seeds, b => Assert.StartsWith("https://", b.Url));
        Assert.All(seeds, b => Assert.False(string.IsNullOrWhiteSpace(b.Title)));
        Assert.Equal(seeds.Select(b => b.Url).Distinct().Count(), seeds.Count);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
