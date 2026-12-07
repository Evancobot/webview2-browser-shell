namespace ChromeClone.Core.History;

/// <summary>
/// 历史记录仓储抽象。M2 由 JSON 实现，M3 可换 SQLite 实现而不动上层。
/// 内存态即时变更，靠 <see cref="Flush"/> 持久化（防抖调用）。
/// </summary>
public interface IHistoryRepository
{
    /// <summary>全部非隐藏历史，按调用方需要自行排序。</summary>
    IReadOnlyList<HistoryEntry> GetAll();

    /// <summary>按归一化 URL 精确查找（含隐藏项）；不存在返回 null。</summary>
    HistoryEntry? Find(string normalizedUrl);

    /// <summary>插入或更新一条记录（以归一化 URL 为主键）。</summary>
    void Upsert(HistoryEntry entry);

    /// <summary>删除一条记录。返回是否原本存在。</summary>
    bool Delete(string normalizedUrl);

    /// <summary>把内存中的脏数据原子写盘；无变更时为空操作。</summary>
    void Flush();

    /// <summary>自上次 Flush 后是否有未保存变更。</summary>
    bool IsDirty { get; }
}
