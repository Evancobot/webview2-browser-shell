using System.Text.Json;

namespace ChromeClone.Core.Preferences;

/// <summary>
/// 用户层偏好的 JSON 文件存储（文件名 <c>Preferences</c>，与 Chromium 同名同位）。
/// 采用“写临时文件 → 原子替换”，崩溃也不会留下半截 JSON；加载到损坏文件时备份为
/// <c>Preferences.bad-&lt;时间戳&gt;</c> 后回退空存储，绝不阻断浏览器启动（DoD#2）。
/// 只读写本偏好文件，<see cref="Clear"/> 不触碰同目录的书签/历史等其它数据（DoD#4）。
/// </summary>
public sealed class JsonPreferenceStore : IPreferenceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly object _gate = new();
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly string _filePath;

    public JsonPreferenceStore(string filePath)
    {
        _filePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
        Load();
    }

    public string FilePath => _filePath;

    public IEnumerable<string> Keys
    {
        get { lock (_gate) { return _values.Keys.ToArray(); } }
    }

    public bool TryGet(string key, out object? value)
    {
        lock (_gate)
        {
            return _values.TryGetValue(key, out value);
        }
    }

    public bool Contains(string key)
    {
        lock (_gate)
        {
            return _values.ContainsKey(key);
        }
    }

    public void Set(string key, object? value)
    {
        lock (_gate)
        {
            _values[key] = value;
            Persist();
        }
    }

    public bool Remove(string key)
    {
        lock (_gate)
        {
            if (!_values.Remove(key))
            {
                return false;
            }

            Persist();
            return true;
        }
    }

    /// <summary>恢复默认：仅清空偏好文件内容，同目录其它文件（如 chromeclone.db）保持不动。</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _values.Clear();
            Persist();
        }
    }

    /// <summary>把当前用户偏好快照导出到指定路径（独立文件，原子写），返回导出的文件路径。</summary>
    public string Export(string targetPath)
    {
        ArgumentNullException.ThrowIfNull(targetPath);

        lock (_gate)
        {
            var dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var snapshot = new Dictionary<string, object?>(_values, StringComparer.Ordinal);
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            var tmp = targetPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, targetPath, overwrite: true);
            return targetPath;
        }
    }

    private void Load()
    {
        if (!File.Exists(_filePath))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (var pair in loaded)
            {
                // 保留 JsonElement，PreferenceValue 在读取时按目标类型解析。
                _values[pair.Key] = pair.Value;
            }
        }
        catch (JsonException)
        {
            BackupCorruptFile();
        }
        catch (IOException)
        {
            // 文件被占用/不可读：本次以空存储启动，不备份也不抛出。
        }
        catch (UnauthorizedAccessException)
        {
            // 无权限读取：同上，降级为空存储。
        }
    }

    private void Persist()
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(_values, JsonOptions);
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _filePath, overwrite: true);
    }

    private void BackupCorruptFile()
    {
        try
        {
            var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var backup = $"{_filePath}.bad-{stamp}";
            File.Move(_filePath, backup, overwrite: true);
        }
        catch (IOException)
        {
            // 备份失败也不阻断启动：保留坏文件，本次按空存储运行。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上。
        }
    }
}
