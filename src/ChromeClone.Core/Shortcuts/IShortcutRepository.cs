namespace ChromeClone.Core.Shortcuts;

/// <summary>Omnibox 捷径仓储抽象（M2 JSON 实现，M3 可换 SQLite）。</summary>
public interface IShortcutRepository
{
    IReadOnlyList<ShortcutEntry> GetAll();

    ShortcutEntry? Find(string text);

    /// <summary>插入或按 Text（大小写不敏感）更新。</summary>
    void Upsert(ShortcutEntry entry);

    bool Delete(string text);

    void Flush();

    bool IsDirty { get; }
}
