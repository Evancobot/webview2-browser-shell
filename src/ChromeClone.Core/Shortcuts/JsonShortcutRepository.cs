using System.Text.Json;
using ChromeClone.Core.Navigation;

namespace ChromeClone.Core.Shortcuts;

/// <summary>
/// 捷径的 JSON 仓储：以输入文本 Text（OrdinalIgnoreCase）为主键，原子写 + 损坏容错，
/// 超容量按最旧 LastAccessTime 淘汰。风格与其他 JSON 仓储一致。
/// </summary>
public sealed class JsonShortcutRepository : IShortcutRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;
    private readonly int _capacity;
    private readonly List<ShortcutEntry> _entries;
    private readonly Dictionary<string, ShortcutEntry> _byText;
    private bool _dirty;

    public JsonShortcutRepository(string filePath, int capacity = 1000)
    {
        _path = filePath ?? throw new ArgumentNullException(nameof(filePath));
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new List<ShortcutEntry>();
        _byText = new Dictionary<string, ShortcutEntry>(StringComparer.OrdinalIgnoreCase);
        Load();
    }

    public bool IsDirty => _dirty;

    public IReadOnlyList<ShortcutEntry> GetAll() => _entries;

    public ShortcutEntry? Find(string text)
        => text is not null && _byText.TryGetValue(text, out var entry) ? entry : null;

    public void Upsert(ShortcutEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var key = entry.Text?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            return;
        }

        if (_byText.TryGetValue(key, out var existing))
        {
            existing.FillIntoEdit = entry.FillIntoEdit;
            existing.Url = UrlNormalizer.Normalize(entry.Url);
            existing.Contents = entry.Contents;
            existing.Description = entry.Description;
            existing.Transition = entry.Transition;
            existing.Keyword = entry.Keyword;
            existing.LastAccessTime = entry.LastAccessTime;
            existing.NumberOfHits = entry.NumberOfHits;
        }
        else
        {
            entry.Text = key;
            entry.Url = UrlNormalizer.Normalize(entry.Url);
            _entries.Add(entry);
            _byText[key] = entry;
            EnforceCapacity();
        }

        _dirty = true;
    }

    public bool Delete(string text)
    {
        if (text is null || !_byText.TryGetValue(text, out var entry))
        {
            return false;
        }

        _byText.Remove(entry.Text);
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

        foreach (var entry in _entries.OrderBy(e => e.LastAccessTime).ToList())
        {
            if (_entries.Count <= _capacity)
            {
                break;
            }

            _byText.Remove(entry.Text);
            _entries.Remove(entry);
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

            var loaded = JsonSerializer.Deserialize<List<ShortcutEntry>>(File.ReadAllText(_path), JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (var entry in loaded)
            {
                if (string.IsNullOrWhiteSpace(entry.Text) || _byText.ContainsKey(entry.Text))
                {
                    continue;
                }

                _entries.Add(entry);
                _byText[entry.Text] = entry;
            }
        }
        catch (JsonException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
