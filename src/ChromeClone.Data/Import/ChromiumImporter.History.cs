using System.Runtime.Versioning;
using ChromeClone.Core.Data;
using ChromeClone.Data.Schema;
using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Import;

/// <summary>
/// 只读、异步地把 Edge/Chrome 的 History + Bookmarks 导入我方 SQLite 库。
/// 合规红线：绝不直接打开源 History——先用 FileShare.ReadWrite 复制到临时文件，
/// 再以 ReadOnly 打开副本，finally 删除副本；Bookmarks 以共享读方式读文本到内存。
/// 坏行/缺字段跳过计数而非整批失败；重复导入先清空目标再写，保证幂等不翻倍。
/// </summary>
[UnsupportedOSPlatform("browser")]
public sealed partial class ChromiumImporter
{
    private const int BatchSize = 500;

    private readonly string _connectionString;

    public ChromiumImporter(string connectionString)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        DbSchema.Initialize(_connectionString);
    }

    public Task<ChromiumImportResult> ImportAsync(
        ChromiumProfileLocator.ChromiumProfile profile,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Task.Run(() => ImportCore(profile, progress, cancellationToken), cancellationToken);
    }

    private ChromiumImportResult ImportCore(
        ChromiumProfileLocator.ChromiumProfile profile,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var result = new ChromiumImportResult();

        if (File.Exists(profile.HistoryPath))
        {
            ImportHistory(profile.HistoryPath, result, progress, cancellationToken);
            result.HistoryProcessed = true;
        }

        if (File.Exists(profile.BookmarksPath))
        {
            ImportBookmarks(profile.BookmarksPath, result, progress, cancellationToken);
            result.BookmarksProcessed = true;
        }

        return result;
    }

    private void ImportHistory(
        string sourceHistoryPath,
        ChromiumImportResult result,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var tempCopy = Path.Combine(Path.GetTempPath(), $"chromeclone-import-{Guid.NewGuid():N}.db");
        try
        {
            // 源库可能被浏览器独占并带 rollback journal；共享读复制到临时文件，绝不写源目录。
            CopyWithSharedRead(sourceHistoryPath, tempCopy);

            var sourceConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = tempCopy,
                Mode = SqliteOpenMode.ReadOnly,
            }.ToString();

            using var source = new SqliteConnection(sourceConnectionString);
            source.Open();

            var total = CountRows(source, "urls");
            progress?.Report(new ImportProgress("history", 0, total));

            using var destination = new SqliteConnection(_connectionString);
            destination.Open();

            // 幂等：重复导入先清空目标 urls/visits（visits 外键引用 urls，先删子表）。
            using (var reset = destination.CreateCommand())
            {
                reset.CommandText = "DELETE FROM visits; DELETE FROM urls;";
                reset.ExecuteNonQuery();
            }

            var sourceToDestinationId = ImportUrls(source, destination, result, progress, total, cancellationToken);
            // Chromium 版本演进使 visits 外键列名不同：新版 Edge 为 url，旧版/Chrome 为 foreign_key。
            var visitFkColumn = ResolveVisitForeignKeyColumn(source);
            ImportVisits(source, destination, sourceToDestinationId, visitFkColumn, result, cancellationToken);
        }
        finally
        {
            // source 连接虽已 Dispose，但连接池仍持有文件句柄，会让下面的删除静默失败；
            // 先清空进程内连接池释放句柄（不影响 destination 之外的其它已关闭连接）。
            SqliteConnection.ClearAllPools();
            TryDelete(tempCopy);
            TryDelete(tempCopy + "-wal");
            TryDelete(tempCopy + "-shm");
            TryDelete(tempCopy + "-journal");
        }
    }

    private static Dictionary<long, long> ImportUrls(
        SqliteConnection source,
        SqliteConnection destination,
        ChromiumImportResult result,
        IProgress<ImportProgress>? progress,
        int total,
        CancellationToken cancellationToken)
    {
        var idMap = new Dictionary<long, long>();
        var processed = 0;

        using var read = source.CreateCommand();
        read.CommandText = """
            SELECT id, url, title, visit_count, typed_count, last_visit_time, hidden
            FROM urls;
            """;
        using var reader = read.ExecuteReader();

        SqliteTransaction? transaction = null;
        SqliteCommand? insert = null;
        var inBatch = 0;

        try
        {
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var sourceId = reader.GetInt64(reader.GetOrdinal("id"));
                    var url = reader.IsDBNull(reader.GetOrdinal("url")) ? null : reader.GetString(reader.GetOrdinal("url"));
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        result.Skipped++;
                        continue;
                    }

                    if (transaction is null)
                    {
                        transaction = destination.BeginTransaction();
                        insert = CreateUrlInsert(destination, transaction);
                    }

                    var newId = InsertUrl(insert!, reader, url!);
                    idMap[sourceId] = newId;
                    result.UrlsImported++;
                    inBatch++;
                }
                catch (InvalidOperationException)
                {
                    // 类型不符/空值异常：回滚当前批、跳过坏行，已提交批次不受影响。
                    FinishBatch(ref transaction, ref insert, ref inBatch, commit: false);
                    result.Skipped++;
                }

                processed++;
                if (processed % 64 == 0)
                {
                    progress?.Report(new ImportProgress("history", processed, total));
                }

                if (inBatch >= BatchSize)
                {
                    FinishBatch(ref transaction, ref insert, ref inBatch, commit: true);
                }
            }
        }
        finally
        {
            FinishBatch(ref transaction, ref insert, ref inBatch, commit: true);
            reader.Close();
        }

        progress?.Report(new ImportProgress("history", total, total));
        return idMap;
    }

    private static SqliteCommand CreateUrlInsert(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO urls (url, title, visit_count, typed_count, last_visit_time, hidden, created_time)
            VALUES ($url, $title, $visits, $typed, $last, $hidden, $created);
            SELECT last_insert_rowid();
            """;
        foreach (var name in new[] { "$url", "$title", "$visits", "$typed", "$last", "$hidden", "$created" })
        {
            command.Parameters.Add(new SqliteParameter { ParameterName = name });
        }

        return command;
    }

    private static long InsertUrl(SqliteCommand insert, SqliteDataReader reader, string url)
    {
        var titleOrdinal = reader.GetOrdinal("title");
        var lastVisitUs = reader.GetInt64(reader.GetOrdinal("last_visit_time"));
        var lastVisit = ChromiumTime.FromChromiumMicroseconds(lastVisitUs);
        var epochMs = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var lastVisitMs = new DateTimeOffset(lastVisit).ToUnixTimeMilliseconds();

        insert.Parameters["$url"].Value = url;
        insert.Parameters["$title"].Value = reader.IsDBNull(titleOrdinal) ? DBNull.Value : reader.GetString(titleOrdinal);
        insert.Parameters["$visits"].Value = reader.GetInt32(reader.GetOrdinal("visit_count"));
        insert.Parameters["$typed"].Value = reader.GetInt32(reader.GetOrdinal("typed_count"));
        insert.Parameters["$last"].Value = lastVisitMs;
        insert.Parameters["$hidden"].Value = reader.GetInt32(reader.GetOrdinal("hidden"));
        // Chromium urls 无独立 created_time，用 last_visit_time 兜底，且不早于 Unix 纪元。
        insert.Parameters["$created"].Value = Math.Max(epochMs, lastVisitMs);

        return (long)insert.ExecuteScalar()!;
    }

    private static string ResolveVisitForeignKeyColumn(SqliteConnection source)
    {
        using var command = source.CreateCommand();
        command.CommandText = "PRAGMA table_info(visits);";
        using var reader = command.ExecuteReader();
        var hasForeignKey = false;
        while (reader.Read())
        {
            var name = reader.GetString(reader.GetOrdinal("name"));
            if (name == "foreign_key")
            {
                hasForeignKey = true;
            }
        }

        // 优先旧版列名 foreign_key；新版 Edge 只有 url。两列都在时 foreign_key 是规范外键。
        return hasForeignKey ? "foreign_key" : "url";
    }

    private static void ImportVisits(
        SqliteConnection source,
        SqliteConnection destination,
        Dictionary<long, long> idMap,
        string foreignKeyColumn,
        ChromiumImportResult result,
        CancellationToken cancellationToken)
    {
        using var read = source.CreateCommand();
        // 外键列名运行时探测后以参数化标识符拼接（值仍走参数，列名来自白名单二选一，无注入面）。
        read.CommandText = $"SELECT id, {foreignKeyColumn} AS fk, visit_time, from_visit FROM visits;";
        using var reader = read.ExecuteReader();

        SqliteTransaction? transaction = null;
        SqliteCommand? insert = null;
        var inBatch = 0;

        try
        {
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var sourceUrlId = reader.GetInt64(reader.GetOrdinal("fk"));
                    if (!idMap.TryGetValue(sourceUrlId, out var newUrlId))
                    {
                        result.Skipped++;
                        continue;
                    }

                    if (transaction is null)
                    {
                        transaction = destination.BeginTransaction();
                        insert = CreateVisitInsert(destination, transaction);
                    }

                    var visitTimeUs = reader.GetInt64(reader.GetOrdinal("visit_time"));
                    var visitTimeMs = new DateTimeOffset(
                        ChromiumTime.FromChromiumMicroseconds(visitTimeUs)).ToUnixTimeMilliseconds();

                    var fromOrdinal = reader.GetOrdinal("from_visit");
                    insert!.Parameters["$id"].Value = reader.GetInt64(reader.GetOrdinal("id"));
                    insert.Parameters["$urlId"].Value = newUrlId;
                    insert.Parameters["$time"].Value = visitTimeMs;
                    insert.Parameters["$from"].Value = reader.IsDBNull(fromOrdinal) ? DBNull.Value : reader.GetInt64(fromOrdinal);
                    insert.ExecuteNonQuery();

                    result.VisitsImported++;
                    inBatch++;
                }
                catch (InvalidOperationException)
                {
                    FinishBatch(ref transaction, ref insert, ref inBatch, commit: false);
                    result.Skipped++;
                }

                if (inBatch >= BatchSize)
                {
                    FinishBatch(ref transaction, ref insert, ref inBatch, commit: true);
                }
            }
        }
        finally
        {
            FinishBatch(ref transaction, ref insert, ref inBatch, commit: true);
        }
    }

    private static SqliteCommand CreateVisitInsert(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO visits (id, url_id, visit_time, from_visit)
            VALUES ($id, $urlId, $time, $from);
            """;
        foreach (var name in new[] { "$id", "$urlId", "$time", "$from" })
        {
            command.Parameters.Add(new SqliteParameter { ParameterName = name });
        }

        return command;
    }

    private static void FinishBatch(
        ref SqliteTransaction? transaction,
        ref SqliteCommand? command,
        ref int inBatch,
        bool commit)
    {
        command?.Dispose();
        command = null;
        if (transaction is not null)
        {
            if (commit)
            {
                transaction.Commit();
            }
            else
            {
                transaction.Rollback();
            }

            transaction.Dispose();
            transaction = null;
        }

        inBatch = 0;
    }

    private static int CountRows(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void CopyWithSharedRead(string sourcePath, string destinationPath)
    {
        using var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        source.CopyTo(destination);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 临时副本清理失败不影响导入结果，留在 TEMP 由系统回收。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
