namespace ChromeClone.Core.Preferences;

/// <summary>
/// 用户层读写抽象（四层中的第三层）。生产实现为 Preferences JSON 文件，
/// 测试用内存实现。值以目标托管类型（bool/int/string/string[]）存取。
/// </summary>
public interface IPreferenceStore
{
    bool TryGet(string key, out object? value);

    void Set(string key, object? value);

    bool Contains(string key);

    bool Remove(string key);

    /// <summary>清空全部用户偏好（恢复默认），不得触碰书签/历史等其它数据。</summary>
    void Clear();

    IEnumerable<string> Keys { get; }
}
