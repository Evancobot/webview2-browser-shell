using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Data.Internal;
using ChromeClone.Data.Schema;
using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.History;

/// <summary>
/// 历史仓储的 SQLite 实现，行为对齐 <c>JsonHistoryRepository</c>：
/// 以归一化 URL 为业务唯一键、容量淘汰（隐藏优先、再按最旧 LastVisitTime）、
/// Find 含隐藏项。每次方法调用开短连接（连接池 + WAL），写操作走事务；
/// SQLite 即时落盘，故 <see cref="Flush"/> 为空操作、<see cref="IsDirty"/> 恒 false。
/// </summary>
public sealed class SqliteHistoryRepository : IHistoryRepository
{
    private readonly string _connectionString;
    private readonly int _capacity;

    public SqliteHistoryRepository(string connectionString, int capacity = 5000)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        DbSchema.Initialize(_connectionString);
    }

    public bool IsDirty => false;

    public IReadOnlyList<HistoryEntry> GetAll()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT url, title, visit_count, typed_count, last_visit_time, created_time, hidden
            FROM urls
            ORDER BY id;
            """;
        using var reader = command.ExecuteReader();
        var result = new List<HistoryEntry>();
        while (reader.Read())
        {
            result.Add(ReadEntry(reader));
        }

        return result;
    }

    public HistoryEntry? Find(string normalizedUrl)
    {
        if (normalizedUrl is null)
        {
            return null;
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT url, title, visit_count, typed_count, last_visit_time, created_time, hidden
            FROM urls WHERE url = $url;
            """;
        command.Parameters.AddWithValue("$url", normalizedUrl);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadEntry(reader) : null;
    }

    public void Upsert(HistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var key = UrlNormalizer.Normalize(entry.Url);

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        long existingId;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT id FROM urls WHERE url = $url;";
            find.Parameters.AddWithValue("$url", key);
            var scalar = find.ExecuteScalar();
            existingId = scalar is null ? -1L : (long)scalar;
        }

        if (existingId >= 0)
        {
            // 原地更新，CreatedTime 保留首次入库值（与 JSON 版一致，不写 created_time）。
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE urls SET title = $title, visit_count = $visits, typed_count = $typed,
                    last_visit_time = $last, hidden = $hidden
                WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$id", existingId);
            BindMutable(update, entry);
            update.ExecuteNonQuery();
        }
        else
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO urls (url, title, visit_count, typed_count, last_visit_time, hidden, created_time)
                VALUES ($url, $title, $visits, $typed, $last, $hidden, $created);
                """;
            insert.Parameters.AddWithValue("$url", key);
            BindMutable(insert, entry);
            insert.Parameters.AddWithValue("$created", SqliteTime.ToUnixMilliseconds(entry.CreatedTime));
            insert.ExecuteNonQuery();
        }

        EnforceCapacity(connection, transaction);
        transaction.Commit();
    }

    public bool Delete(string normalizedUrl)
    {
        if (normalizedUrl is null)
        {
            return false;
        }

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        long id;
        using (var find = connection.CreateCommand())
        {
            find.Transaction = transaction;
            find.CommandText = "SELECT id FROM urls WHERE url = $url;";
            find.Parameters.AddWithValue("$url", normalizedUrl);
            var scalar = find.ExecuteScalar();
            if (scalar is null)
            {
                transaction.Rollback();
                return false;
            }

            id = (long)scalar;
        }

        // visits.url_id 外键引用 urls，先删访问明细再删主行。
        using (var deleteVisits = connection.CreateCommand())
        {
            deleteVisits.Transaction = transaction;
            deleteVisits.CommandText = "DELETE FROM visits WHERE url_id = $id;";
            deleteVisits.Parameters.AddWithValue("$id", id);
            deleteVisits.ExecuteNonQuery();
        }

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM urls WHERE id = $id;";
            delete.Parameters.AddWithValue("$id", id);
            var affected = delete.ExecuteNonQuery();
            transaction.Commit();
            return affected > 0;
        }
    }

    public void Flush()
    {
        // SQLite 每次写操作已即时提交，无内存脏数据需要刷盘。
    }

    private void EnforceCapacity(SqliteConnection connection, SqliteTransaction transaction)
    {
        long count;
        using (var countCommand = connection.CreateCommand())
        {
            countCommand.Transaction = transaction;
            countCommand.CommandText = "SELECT COUNT(*) FROM urls;";
            count = (long)countCommand.ExecuteScalar()!;
        }

        var over = (int)(count - _capacity);
        if (over <= 0)
        {
            return;
        }

        // 与 JSON 版一致：先淘汰隐藏项（最旧 LastVisitTime 优先），仍超额再按最旧访问淘汰。
        using var evict = connection.CreateCommand();
        evict.Transaction = transaction;
        evict.CommandText = """
            DELETE FROM urls WHERE id IN (
                SELECT id FROM urls
                ORDER BY hidden DESC, last_visit_time ASC, id ASC
                LIMIT $limit
            );
            """;
        evict.Parameters.AddWithValue("$limit", over);
        evict.ExecuteNonQuery();
    }

    private static void BindMutable(SqliteCommand command, HistoryEntry entry)
    {
        command.Parameters.AddWithValue("$title", entry.Title);
        command.Parameters.AddWithValue("$visits", entry.VisitCount);
        command.Parameters.AddWithValue("$typed", entry.TypedCount);
        command.Parameters.AddWithValue("$last", SqliteTime.ToUnixMilliseconds(entry.LastVisitTime));
        command.Parameters.AddWithValue("$hidden", entry.Hidden ? 1 : 0);
    }

    private static HistoryEntry ReadEntry(SqliteDataReader reader) => new()
    {
        Url = reader.GetString(reader.GetOrdinal("url")),
        Title = reader.IsDBNull(reader.GetOrdinal("title")) ? string.Empty : reader.GetString(reader.GetOrdinal("title")),
        VisitCount = reader.GetInt32(reader.GetOrdinal("visit_count")),
        TypedCount = reader.GetInt32(reader.GetOrdinal("typed_count")),
        LastVisitTime = SqliteTime.FromUnixMilliseconds(reader.GetInt64(reader.GetOrdinal("last_visit_time"))),
        CreatedTime = SqliteTime.FromUnixMilliseconds(reader.GetInt64(reader.GetOrdinal("created_time"))),
        Hidden = reader.GetInt32(reader.GetOrdinal("hidden")) != 0,
    };

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }
}
