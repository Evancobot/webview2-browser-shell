using System.Text.Json;
using ChromeClone.Core.Navigation;

namespace ChromeClone.Core.Bookmarks;

/// <summary>
/// 书签的 JSON 仓储：原子写 + 损坏容错，风格与 JsonHistoryRepository 一致。
/// 以归一化 URL 去重（同 URL 重复添加只更新标题，不新增），Id 为主键供删除。
/// </summary>
public sealed class JsonBookmarkRepository : IBookmarkRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;
    private readonly List<BookmarkEntry> _entries;
    private readonly Dictionary<string, BookmarkEntry> _byUrl;
    private bool _dirty;

    public JsonBookmarkRepository(string filePath)
    {
        _path = filePath ?? throw new ArgumentNullException(nameof(filePath));
        _entries = new List<BookmarkEntry>();
        _byUrl = new Dictionary<string, BookmarkEntry>(StringComparer.Ordinal);
        Load();
    }

    public bool IsDirty => _dirty;

    public IReadOnlyList<BookmarkEntry> GetAll() => _entries;

    public bool Exists(string normalizedUrl)
        => normalizedUrl is not null && _byUrl.ContainsKey(UrlNormalizer.Normalize(normalizedUrl));

    public void Upsert(BookmarkEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var key = UrlNormalizer.Normalize(entry.Url);

        if (_byUrl.TryGetValue(key, out var existing))
        {
            existing.Title = entry.Title;
        }
        else
        {
            entry.Url = key;
            if (string.IsNullOrWhiteSpace(entry.Id))
            {
                entry.Id = Guid.NewGuid().ToString("N");
            }
            _entries.Add(entry);
            _byUrl[key] = entry;
        }

        _dirty = true;
    }

    public bool Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var entry = _entries.FirstOrDefault(e => e.Id == id);
        if (entry is null)
        {
            return false;
        }

        _byUrl.Remove(entry.Url);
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

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<List<BookmarkEntry>>(File.ReadAllText(_path), JsonOptions);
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

                var key = UrlNormalizer.Normalize(entry.Url);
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
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
