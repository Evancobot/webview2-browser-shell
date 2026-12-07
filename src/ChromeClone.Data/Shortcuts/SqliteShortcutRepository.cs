using ChromeClone.Core.Navigation;
using ChromeClone.Core.Shortcuts;
using ChromeClone.Data.Internal;
using ChromeClone.Data.Schema;
using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Shortcuts;

/// <summary>
/// Omnibox 捷径仓储的 SQLite 实现，行为对齐 <c>JsonShortcutRepository</c>：
/// 以输入文本 Text 为主键（SQLite NOCASE 排序实现 OrdinalIgnoreCase 查找）、
/// URL 归一化存储、空文本忽略、容量按最旧 LastAccessTime 淘汰。
/// SQLite 即时落盘，<see cref="Flush"/> 为空操作、<see cref="IsDirty"/> 恒 false。
/// </summary>
public sealed class SqliteShortcutRepository : IShortcutRepository
{
    private readonly string _connectionString;
    private readonly int _capacity;

    public SqliteShortcutRepository(string connectionString, int capacity = 1000)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        DbSchema.Initialize(_connectionString);
    }

    public bool IsDirty => false;

    public IReadOnlyList<ShortcutEntry> GetAll()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT text, fill_into_edit, url, contents, description, transition, keyword,
                   last_access_time, number_of_hits
            FROM omni_shortcuts
            ORDER BY id;
            """;
        using var reader = command.ExecuteReader();
        var result = new List<ShortcutEntry>();
        while (reader.Read())
        {
            result.Add(ReadEntry(reader));
        }

        return result;
    }

    public ShortcutEntry? Find(string text)
    {
        if (text is null)
        {
            return null;
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT text, fill_into_edit, url, contents, description, transition, keyword,
                   last_access_time, number_of_hits
            FROM omni_shortcuts WHERE text = $text;
            """;
        command.Parameters.AddWithValue("$text", text);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    public void Upsert(ShortcutEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var key = entry.Text?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            return;
        }

        var normalizedUrl = UrlNormalizer.Normalize(entry.Url);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        bool exists;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT rowid FROM omni_shortcuts WHERE text = $text;";
            find.Parameters.AddWithValue("$text", key);
            exists = find.ExecuteScalar() is not null;
        }

        if (exists)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE omni_shortcuts SET fill_into_edit = $fill, url = $url, contents = $contents,
                    description = $description, transition = $transition, keyword = $keyword,
                    last_access_time = $last, number_of_hits = $hits
                WHERE text = $text;
                """;
            BindColumns(update, key, normalizedUrl, entry);
            update.ExecuteNonQuery();
        }
        else
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO omni_shortcuts (id, text, fill_into_edit, url, contents, description,
                    transition, keyword, last_access_time, number_of_hits)
                VALUES ($id, $text, $fill, $url, $contents, $description, $transition, $keyword, $last, $hits);
                """;
            insert.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("N"));
            BindColumns(insert, key, normalizedUrl, entry);
            insert.ExecuteNonQuery();
        }

        EnforceCapacity(connection, transaction);
        transaction.Commit();
    }

    public bool Delete(string text)
    {
        if (text is null)
        {
            return false;
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM omni_shortcuts WHERE text = $text;";
        command.Parameters.AddWithValue("$text", text);
        return command.ExecuteNonQuery() > 0;
    }

    public void Flush()
    {
        // SQLite 每次写操作已即时提交。
    }

    private void EnforceCapacity(SqliteConnection connection, SqliteTransaction transaction)
    {
        long count;
        using (var countCommand = connection.CreateCommand())
        {
            countCommand.Transaction = transaction;
            countCommand.CommandText = "SELECT COUNT(*) FROM omni_shortcuts;";
            count = (long)countCommand.ExecuteScalar()!;
        }

        var over = (int)(count - _capacity);
        if (over <= 0)
        {
            return;
        }

        using var evict = connection.CreateCommand();
        evict.Transaction = transaction;
        evict.CommandText = """
            DELETE FROM omni_shortcuts WHERE id IN (
                SELECT id FROM omni_shortcuts
                ORDER BY last_access_time ASC, id ASC
                LIMIT $limit
            );
            """;
        evict.Parameters.AddWithValue("$limit", over);
        evict.ExecuteNonQuery();
    }

    private static void BindColumns(SqliteCommand command, string text, string normalizedUrl, ShortcutEntry entry)
    {
        command.Parameters.AddWithValue("$text", text);
        command.Parameters.AddWithValue("$fill", NullIfEmpty(entry.FillIntoEdit));
        command.Parameters.AddWithValue("$url", NullIfEmpty(normalizedUrl));
        command.Parameters.AddWithValue("$contents", NullIfEmpty(entry.Contents));
        command.Parameters.AddWithValue("$description", NullIfEmpty(entry.Description));
        command.Parameters.AddWithValue("$transition", (int)entry.Transition);
        command.Parameters.AddWithValue("$keyword", (object?)entry.Keyword ?? DBNull.Value);
        command.Parameters.AddWithValue("$last", SqliteTime.ToUnixMilliseconds(entry.LastAccessTime));
        command.Parameters.AddWithValue("$hits", entry.NumberOfHits);
    }

    private static ShortcutEntry ReadEntry(SqliteDataReader reader)
    {
        var keywordOrdinal = reader.GetOrdinal("keyword");
        return new ShortcutEntry
        {
            Text = reader.GetString(reader.GetOrdinal("text")),
            FillIntoEdit = GetStringOrEmpty(reader, "fill_into_edit"),
            Url = GetStringOrEmpty(reader, "url"),
            Contents = GetStringOrEmpty(reader, "contents"),
            Description = GetStringOrEmpty(reader, "description"),
            Transition = (PageTransition)reader.GetInt32(reader.GetOrdinal("transition")),
            Keyword = reader.IsDBNull(keywordOrdinal) ? null : reader.GetString(keywordOrdinal),
            LastAccessTime = SqliteTime.FromUnixMilliseconds(reader.GetInt64(reader.GetOrdinal("last_access_time"))),
            NumberOfHits = reader.GetInt32(reader.GetOrdinal("number_of_hits")),
        };
    }

    private static string GetStringOrEmpty(SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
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
