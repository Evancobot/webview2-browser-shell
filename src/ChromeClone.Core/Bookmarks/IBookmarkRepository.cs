namespace ChromeClone.Core.Bookmarks;

/// <summary>书签仓储抽象（M2 JSON 实现，M3 可换 SQLite）。</summary>
public interface IBookmarkRepository
{
    IReadOnlyList<BookmarkEntry> GetAll();

    bool Exists(string normalizedUrl);

    void Upsert(BookmarkEntry entry);

    bool Delete(string id);

    void Flush();

    bool IsDirty { get; }
}
