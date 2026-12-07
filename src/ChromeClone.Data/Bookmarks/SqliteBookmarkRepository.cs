using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.Navigation;
using ChromeClone.Data.Internal;
using ChromeClone.Data.Schema;
using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Bookmarks;

/// <summary>
/// 书签仓储的 SQLite 实现。普通链接沿用 <c>JsonBookmarkRepository</c> 的归一化 URL 去重语义
/// （同 URL 只更新标题、不新增；Id 为主键）；M3 起承载树形文件夹，
/// 文件夹节点无 URL、按 Id 去重。删除文件夹时在单事务内递归删除整棵子树。
/// SQLite 即时落盘，<see cref="Flush"/> 为空操作、<see cref="IsDirty"/> 恒 false。
/// </summary>
public sealed class SqliteBookmarkRepository : IBookmarkRepository
{
    private readonly string _connectionString;

    public SqliteBookmarkRepository(string connectionString)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        DbSchema.Initialize(_connectionString);
    }

    public bool IsDirty => false;

    public IReadOnlyList<BookmarkEntry> GetAll()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, parent_id, type, name, url, position, date_added
            FROM bookmarks
            ORDER BY position, id;
            """;
        using var reader = command.ExecuteReader();
        var result = new List<BookmarkEntry>();
        while (reader.Read())
        {
            result.Add(ReadEntry(reader));
        }

        return result;
    }

    public bool Exists(string normalizedUrl)
    {
        if (normalizedUrl is null)
        {
            return false;
        }

        var key = UrlNormalizer.Normalize(normalizedUrl);
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM bookmarks WHERE url = $url;";
        command.Parameters.AddWithValue("$url", key);
        return (long)command.ExecuteScalar()! > 0;
    }

    public void Upsert(BookmarkEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Type == BookmarkNodeType.Folder)
        {
            UpsertFolder(entry);
            return;
        }

        var key = UrlNormalizer.Normalize(entry.Url);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        long? existingId = null;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT rowid FROM bookmarks WHERE url = $url;";
            find.Parameters.AddWithValue("$url", key);
            var scalar = find.ExecuteScalar();
            if (scalar is not null)
            {
                existingId = (long)scalar;
            }
        }

        if (existingId is not null)
        {
            // 同 URL 去重：只更新标题（对齐 JSON 版），保留原 Id/层级/位置。
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE bookmarks SET name = $name WHERE url = $url;";
            update.Parameters.AddWithValue("$name", NullIfEmpty(entry.Title));
            update.Parameters.AddWithValue("$url", key);
            update.ExecuteNonQuery();
        }
        else
        {
            var id = string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id;
            InsertRow(connection, transaction, id, entry.ParentId, BookmarkNodeType.Url,
                entry.Title, key, entry.Position, entry.CreatedTime);
        }

        transaction.Commit();
    }

    public bool Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        // 递归收集子树：从目标节点起沿 parent_id 向下，文件夹会带上全部后代。
        var toDelete = new List<string>();
        var frontier = new Queue<string>();
        frontier.Enqueue(id);

        while (frontier.Count > 0)
        {
            var current = frontier.Dequeue();
            toDelete.Add(current);

            using var children = connection.CreateCommand();
            children.Transaction = transaction;
            children.CommandText = "SELECT id FROM bookmarks WHERE parent_id = $parent;";
            children.Parameters.AddWithValue("$parent", current);
            using var reader = children.ExecuteReader();
            while (reader.Read())
            {
                frontier.Enqueue(reader.GetString(0));
            }
        }

        var affected = 0;
        foreach (var nodeId in toDelete)
        {
            using var delete = connection.CreateCommand();
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM bookmarks WHERE id = $id;";
            delete.Parameters.AddWithValue("$id", nodeId);
            affected += delete.ExecuteNonQuery();
        }

        transaction.Commit();
        return affected > 0;
    }

    public void Flush()
    {
        // SQLite 每次写操作已即时提交。
    }

    private void UpsertFolder(BookmarkEntry entry)
    {
        var id = string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id;

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        long? existing = null;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT rowid FROM bookmarks WHERE id = $id;";
            find.Parameters.AddWithValue("$id", id);
            var scalar = find.ExecuteScalar();
            existing = scalar is null ? null : (long)scalar;
        }

        if (existing is not null)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE bookmarks SET parent_id = $parent, type = $type, name = $name,
                    url = NULL, position = $position
                WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$id", id);
            update.Parameters.AddWithValue("$parent", (object?)entry.ParentId ?? DBNull.Value);
            update.Parameters.AddWithValue("$type", (int)BookmarkNodeType.Folder);
            update.Parameters.AddWithValue("$name", NullIfEmpty(entry.Title));
            update.Parameters.AddWithValue("$position", entry.Position);
            update.ExecuteNonQuery();
        }
        else
        {
            InsertRow(connection, transaction, id, entry.ParentId, BookmarkNodeType.Folder,
                entry.Title, url: null, entry.Position, entry.CreatedTime);
        }

        transaction.Commit();
    }

    private static void InsertRow(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string id,
        string? parentId,
        BookmarkNodeType type,
        string name,
        string? url,
        int position,
        DateTimeOffset createdTime)
    {
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO bookmarks (id, parent_id, type, name, url, position, date_added)
            VALUES ($id, $parent, $type, $name, $url, $position, $dateAdded);
            """;
        insert.Parameters.AddWithValue("$id", id);
        insert.Parameters.AddWithValue("$parent", (object?)parentId ?? DBNull.Value);
        insert.Parameters.AddWithValue("$type", (int)type);
        insert.Parameters.AddWithValue("$name", NullIfEmpty(name));
        insert.Parameters.AddWithValue("$url", (object?)url ?? DBNull.Value);
        insert.Parameters.AddWithValue("$position", position);
        insert.Parameters.AddWithValue("$dateAdded", SqliteTime.ToUnixMilliseconds(createdTime));
        insert.ExecuteNonQuery();
    }

    private static BookmarkEntry ReadEntry(SqliteDataReader reader)
    {
        var typeOrdinal = reader.GetOrdinal("type");
        var parentOrdinal = reader.GetOrdinal("parent_id");
        var urlOrdinal = reader.GetOrdinal("url");
        var nameOrdinal = reader.GetOrdinal("name");

        return new BookmarkEntry
        {
            Id = reader.GetString(reader.GetOrdinal("id")),
            ParentId = reader.IsDBNull(parentOrdinal) ? null : reader.GetString(parentOrdinal),
            Type = (BookmarkNodeType)reader.GetInt32(typeOrdinal),
            Title = reader.IsDBNull(nameOrdinal) ? string.Empty : reader.GetString(nameOrdinal),
            Url = reader.IsDBNull(urlOrdinal) ? string.Empty : reader.GetString(urlOrdinal),
            Position = reader.GetInt32(reader.GetOrdinal("position")),
            CreatedTime = SqliteTime.FromUnixMilliseconds(reader.GetInt64(reader.GetOrdinal("date_added"))),
        };
    }

    private static object NullIfEmpty(string value)
        => string.IsNullOrEmpty(value) ? DBNull.Value : value;

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
