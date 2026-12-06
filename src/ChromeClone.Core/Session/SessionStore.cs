using System.IO;
using System.Text.Json;
using ChromeClone.Core.Tabs;

namespace ChromeClone.Core.Session;

/// <summary>
/// Reads/writes <see cref="SessionSnapshot"/> as JSON with an atomic
/// write-then-replace strategy, so a crash mid-write can never leave a
/// half-written session file. A corrupt/unreadable file degrades to null
/// (fresh start) rather than throwing into the UI.
/// </summary>
public sealed class SessionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;

    public SessionStore(string filePath)
    {
        _filePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
    }

    public string FilePath => _filePath;

    public void Save(SessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        var tmp = _filePath + ".tmp";

        // Write to a sibling temp file, flush, then atomically replace.
        File.WriteAllText(tmp, json);
        File.Move(tmp, _filePath, overwrite: true);
    }

    public SessionSnapshot? Load()
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var snapshot = JsonSerializer.Deserialize<SessionSnapshot>(json, JsonOptions);
            return snapshot?.Tabs is { Count: > 0 } ? snapshot : null;
        }
        catch (JsonException)
        {
            return null; // Corrupt JSON: start a fresh session.
        }
        catch (IOException)
        {
            return null; // Locked or unreadable file: start a fresh session.
        }
    }

    public void MarkClean()
    {
        var snapshot = Load() ?? new SessionSnapshot();
        snapshot.LastExitClean = true;
        snapshot.SavedAt = DateTimeOffset.UtcNow;
        Save(snapshot);
    }

    public void Delete()
    {
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }
    }

    public static ClosedTabEntrySnapshot ToSnapshot(ClosedTabEntry entry) =>
        new()
        {
            Title = entry.Title,
            Url = entry.Url,
            ClosedAt = entry.ClosedAt,
        };

    public static ClosedTabEntry FromSnapshot(ClosedTabEntrySnapshot s) =>
        new(s.Title, s.Url, s.ClosedAt);
}
