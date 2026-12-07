using ChromeClone.Core.Bookmarks;
using ChromeClone.Data.Bookmarks;
using Xunit;

namespace ChromeClone.Data.Tests;

public class SqliteBookmarkRepositoryTests : SqliteTestBase
{
    private SqliteBookmarkRepository CreateSut() => new(ConnectionString);

    private static BookmarkEntry Mark(string url, string title, string? id = null)
        => new()
        {
            Id = id ?? Guid.NewGuid().ToString("N"),
            Url = url,
            Title = title,
            CreatedTime = DateTimeOffset.UtcNow,
        };

    private static BookmarkEntry Folder(string id, string title, string? parentId = null, int position = 0)
        => new()
        {
            Id = id,
            Type = BookmarkNodeType.Folder,
            Title = title,
            ParentId = parentId,
            Position = position,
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
    public void UpsertThenReopen_RoundTrips()
    {
        var sut = CreateSut();
        sut.Upsert(Mark("https://www.bing.com/", "Bing"));

        var reloaded = CreateSut();
        var entry = Assert.Single(reloaded.GetAll());
        Assert.Equal("Bing", entry.Title);
        Assert.False(string.IsNullOrWhiteSpace(entry.Id));
        Assert.Equal(BookmarkNodeType.Url, entry.Type);
    }

    [Fact]
    public void Upsert_SameUrl_DeduplicatesAndUpdatesTitle()
    {
        var sut = CreateSut();
        sut.Upsert(Mark("https://Example.com:443/", "Old"));
        sut.Upsert(Mark("https://example.com/", "New"));

        var entry = Assert.Single(sut.GetAll());
        Assert.Equal("New", entry.Title);
        Assert.True(sut.Exists("https://example.com/"));
    }

    [Fact]
    public void Delete_ById_RemovesAndPersists()
    {
        var sut = CreateSut();
        var mark = Mark("https://example.com", "T");
        sut.Upsert(mark);

        Assert.True(sut.Delete(mark.Id));

        Assert.Empty(CreateSut().GetAll());
    }

    [Fact]
    public void Delete_UnknownId_ReturnsFalse()
    {
        var sut = CreateSut();
        Assert.False(sut.Delete("does-not-exist"));
    }

    [Fact]
    public void Folders_RoundTripTreeFields()
    {
        var sut = CreateSut();
        sut.Upsert(Folder("root-folder", "收藏夹", parentId: null, position: 0));
        sut.Upsert(new BookmarkEntry
        {
            Id = "child-1",
            Type = BookmarkNodeType.Url,
            Title = "Child",
            Url = "https://example.com/child",
            ParentId = "root-folder",
            Position = 0,
            CreatedTime = DateTimeOffset.UtcNow,
        });

        var reloaded = CreateSut().GetAll();
        var folder = Assert.Single(reloaded, b => b.Id == "root-folder");
        Assert.Equal(BookmarkNodeType.Folder, folder.Type);
        Assert.Null(folder.ParentId);
        Assert.Equal(0, folder.Position);

        var child = Assert.Single(reloaded, b => b.Id == "child-1");
        Assert.Equal("root-folder", child.ParentId);
        Assert.Equal(BookmarkNodeType.Url, child.Type);
    }

    [Fact]
    public void Delete_Folder_RecursivelyDeletesSubtreeInOneCommit()
    {
        var sut = CreateSut();
        // 三棵节点：folder -> childFolder -> leaf，外加一个不相关顶层链接。
        sut.Upsert(Folder("folder", "F"));
        sut.Upsert(Folder("child-folder", "CF", parentId: "folder", position: 0));
        sut.Upsert(new BookmarkEntry
        {
            Id = "leaf",
            Url = "https://example.com/leaf",
            Title = "Leaf",
            ParentId = "child-folder",
            CreatedTime = DateTimeOffset.UtcNow,
        });
        var unrelated = Mark("https://example.com/keep", "Keep");
        sut.Upsert(unrelated);

        Assert.True(sut.Delete("folder"));

        var remaining = sut.GetAll();
        Assert.Single(remaining);
        Assert.Equal(unrelated.Id, remaining[0].Id);
    }

    [Fact]
    public void Upsert_FolderWithSameId_UpdatesInsteadOfDuplicating()
    {
        var sut = CreateSut();
        sut.Upsert(Folder("f1", "Old Name"));
        sut.Upsert(Folder("f1", "New Name", position: 2));

        var folder = Assert.Single(sut.GetAll(), b => b.Id == "f1");
        Assert.Equal("New Name", folder.Title);
        Assert.Equal(2, folder.Position);
    }
}
