using System.Runtime.Versioning;
using System.Text.Json;
using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.Data;
using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Import;

[UnsupportedOSPlatform("browser")]
public sealed partial class ChromiumImporter
{
    // 标准的三棵书签根；workspaces_v2 等非标准根不在此列，自动跳过。
    private static readonly string[] StandardRoots = { "bookmark_bar", "other", "synced" };

    private void ImportBookmarks(
        string sourceBookmarksPath,
        ChromiumImportResult result,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        // 共享读把文本读到内存即释放句柄，不写源文件。
        string json;
        using (var stream = new FileStream(
                   sourceBookmarksPath,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(stream))
        {
            json = reader.ReadToEnd();
        }

        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("roots", out var roots))
        {
            return;
        }

        // 先收集全部节点（父在前、子在后），再在单事务内幂等重写 bookmarks 表。
        var nodes = new List<BookmarkEntry>();
        foreach (var rootName in StandardRoots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (roots.TryGetProperty(rootName, out var rootElement))
            {
                // 根本身作为顶层文件夹导入，其子节点 ParentId 指向根 guid。
                var rootEntry = ReadNode(rootElement, parentId: null);
                if (rootEntry is not null)
                {
                    nodes.Add(rootEntry);
                    CollectChildren(rootElement, rootEntry.Id, nodes, cancellationToken);
                }
            }
        }

        progress?.Report(new ImportProgress("bookmarks", 0, nodes.Count));
        WriteBookmarks(nodes);
        result.BookmarksImported = nodes.Count;
        progress?.Report(new ImportProgress("bookmarks", nodes.Count, nodes.Count));
    }

    private static void CollectChildren(
        JsonElement parentElement,
        string parentId,
        List<BookmarkEntry> nodes,
        CancellationToken cancellationToken)
    {
        if (!parentElement.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var position = 0;
        foreach (var child in children.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = ReadNode(child, parentId, position);
            if (entry is null)
            {
                position++;
                continue;
            }

            nodes.Add(entry);

            if (entry.Type == BookmarkNodeType.Folder)
            {
                CollectChildren(child, entry.Id, nodes, cancellationToken);
            }

            position++;
        }
    }

    private static BookmarkEntry? ReadNode(JsonElement element, string? parentId, int position = 0)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("type", out var typeElement))
        {
            return null;
        }

        var typeText = typeElement.GetString();
        var isFolder = string.Equals(typeText, "folder", StringComparison.Ordinal);
        if (!isFolder && !string.Equals(typeText, "url", StringComparison.Ordinal))
        {
            return null;
        }

        var id = GetNonEmptyString(element, "guid")
            ?? DeterministicId(element, parentId, position);
        var name = GetNonEmptyString(element, "name") ?? string.Empty;
        var url = isFolder ? string.Empty : (GetNonEmptyString(element, "url") ?? string.Empty);
        var dateAddedUs = GetInt64(element, "date_added");
        var created = dateAddedUs is > 0
            ? new DateTimeOffset(ChromiumTime.FromChromiumMicroseconds(dateAddedUs.Value))
            : DateTimeOffset.UtcNow;

        return new BookmarkEntry
        {
            Id = id,
            ParentId = parentId,
            Type = isFolder ? BookmarkNodeType.Folder : BookmarkNodeType.Url,
            Title = name,
            Url = url,
            Position = position,
            CreatedTime = created,
        };
    }

    private static string? GetNonEmptyString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
           && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static long? GetInt64(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetInt64(),
            JsonValueKind.String when long.TryParse(value.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    private static string DeterministicId(JsonElement element, string? parentId, int position)
    {
        // guid 缺失时用稳定素材派生确定性 id，保证重复导入不产生新主键（不引入额外哈希包）。
        var seed = $"{parentId}|{position}|{GetNonEmptyString(element, "url") ?? GetNonEmptyString(element, "name") ?? "node"}";
        unchecked
        {
            var hash = 23L;
            foreach (var c in seed)
            {
                hash = (hash * 31) + c;
            }

            return $"{(ulong)hash:x16}{position:x16}";
        }
    }

    private void WriteBookmarks(IReadOnlyList<BookmarkEntry> nodes)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        // 幂等：整棵书签树每次导入整体重写。
        using (var reset = connection.CreateCommand())
        {
            reset.Transaction = transaction;
            reset.CommandText = "DELETE FROM bookmarks;";
            reset.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO bookmarks (id, parent_id, type, name, url, position, date_added)
            VALUES ($id, $parent, $type, $name, $url, $position, $dateAdded);
            """;
        foreach (var parameterName in new[] { "$id", "$parent", "$type", "$name", "$url", "$position", "$dateAdded" })
        {
            insert.Parameters.Add(new SqliteParameter { ParameterName = parameterName });
        }

        foreach (var node in nodes)
        {
            insert.Parameters["$id"].Value = node.Id;
            insert.Parameters["$parent"].Value = (object?)node.ParentId ?? DBNull.Value;
            insert.Parameters["$type"].Value = (int)node.Type;
            insert.Parameters["$name"].Value = string.IsNullOrEmpty(node.Title) ? DBNull.Value : node.Title;
            insert.Parameters["$url"].Value = string.IsNullOrEmpty(node.Url) ? DBNull.Value : node.Url;
            insert.Parameters["$position"].Value = node.Position;
            insert.Parameters["$dateAdded"].Value = node.CreatedTime.ToUnixTimeMilliseconds();
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }
}
