namespace ChromeClone.Core.Preferences;

/// <summary>线程无关的内存用户存储，供单元测试与临时场景使用。</summary>
public sealed class InMemoryPreferenceStore : IPreferenceStore
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

    public bool TryGet(string key, out object? value) => _values.TryGetValue(key, out value);

    public void Set(string key, object? value) => _values[key] = value;

    public bool Contains(string key) => _values.ContainsKey(key);

    public bool Remove(string key) => _values.Remove(key);

    public void Clear() => _values.Clear();

    public IEnumerable<string> Keys => _values.Keys;
}
