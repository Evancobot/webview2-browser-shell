using System.Text.Json;
using ChromeClone.Core.Navigation;

namespace ChromeClone.Core.History;

/// <summary>
/// 基于单个 JSON 文件的历史仓储：构造时加载（缺失/损坏→空列表不抛），
/// 内存 List 即时变更 + 脏标记，<see cref="Flush"/> 走 .tmp + File.Move 原子覆盖
/// （与 SessionStore 同范式）。超容量时淘汰：优先隐藏项，再按最旧 LastVisitTime。
/// </summary>
public sealed class JsonHistoryRepository : IHistoryRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;
    private readonly int _capacity;
    private readonly List<HistoryEntry> _entries;
    private readonly Dictionary<string, HistoryEntry> _byUrl;
    private bool _dirty;

    public JsonHistoryRepository(string filePath, int capacity = 5000)
    {
        _path = filePath ?? throw new ArgumentNullException(nameof(filePath));
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new List<HistoryEntry>();
        _byUrl = new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
        Load();
    }

    public bool IsDirty => _dirty;

    public IReadOnlyList<HistoryEntry> GetAll() => _entries;

    public HistoryEntry? Find(string normalizedUrl)
        => normalizedUrl is not null && _byUrl.TryGetValue(normalizedUrl, out var entry) ? entry : null;

    public void Upsert(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var key = NormalizeKey(entry.Url);

        if (_byUrl.TryGetValue(key, out var existing))
        {
            // 原地更新，保持列表位置稳定。
            existing.Title = entry.Title;
            existing.VisitCount = entry.VisitCount;
            existing.TypedCount = entry.TypedCount;
            existing.LastVisitTime = entry.LastVisitTime;
            existing.Hidden = entry.Hidden;
            // CreatedTime 保留首次入库值，不被覆盖。
        }
        else
        {
            entry.Url = key;
            _entries.Add(entry);
            _byUrl[key] = entry;
            EnforceCapacity();
        }

        _dirty = true;
    }

    public bool Delete(string normalizedUrl)
    {
        if (normalizedUrl is null || !_byUrl.TryGetValue(normalizedUrl, out var entry))
        {
            return false;
        }

        _byUrl.Remove(normalizedUrl);
        _entries.Remove(entry);
        _dirty = true;
        return true;
    }

    public void Flush()
    {
        if (!_dirty)
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
            _dirty = false;
        }
        catch (IOException)
        {
            // 与 SessionStore 一致：存储失败不崩浏览器，下次 Flush 重试。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(_path), JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (var entry in loaded)
            {
                if (string.IsNullOrWhiteSpace(entry.Url))
                {
                    continue;
                }

                var key = NormalizeKey(entry.Url);
                entry.Url = key;
                if (!_byUrl.ContainsKey(key))
                {
                    _entries.Add(entry);
                    _byUrl[key] = entry;
                }
            }
        }
        catch (JsonException)
        {
            // 损坏文件：当作空历史，不抛。
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void EnforceCapacity()
    {
        if (_entries.Count <= _capacity)
        {
            return;
        }

        // 优先淘汰隐藏项；仍超额再淘汰最旧访问。每次只移除到容量线。
        var hidden = _entries.Where(e => e.Hidden)
            .OrderBy(e => e.LastVisitTime)
            .ToList();

        foreach (var entry in hidden)
        {
            if (_entries.Count <= _capacity)
            {
                break;
            }

            RemoveEntry(entry);
        }

        if (_entries.Count <= _capacity)
        {
            return;
        }

        foreach (var entry in _entries.OrderBy(e => e.LastVisitTime).ToList())
        {
            if (_entries.Count <= _capacity)
            {
                break;
            }

            RemoveEntry(entry);
        }
    }

    private void RemoveEntry(HistoryEntry entry)
    {
        _byUrl.Remove(entry.Url);
        _entries.Remove(entry);
    }

    private static string NormalizeKey(string url) => UrlNormalizer.Normalize(url);
}
