using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Schema;

/// <summary>
/// 我方 SQLite 库的建表与版本迁移。按 PRAGMA user_version 做幂等迁移：
/// 每个版本只跑一次，已到 <see cref="CurrentVersion"/> 的库直接返回，重复初始化不报错、不重建。
/// 仅作用于我方库；Edge/Chrome 源库一律只读打开副本，不走这里。
/// </summary>
public static class DbSchema
{
    /// <summary>当前迁移版本。v1=五表骨架；v2=补 urls.created_time 并让 omni_shortcuts 对齐 Core 模型。</summary>
    public const int CurrentVersion = 2;

    /// <summary>按连接串打开连接并确保 schema 就绪（组合根/测试用）。</summary>
    public static void Initialize(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        Initialize(connection);
    }

    /// <summary>在已打开的连接上确保 schema 就绪（幂等）。</summary>
    public static void Initialize(SqliteConnection connection)
    {
        // foreign_keys 是连接级开关，每个连接都要打开。
        ExecutePragma(connection, "PRAGMA foreign_keys=ON;");

        // journal_mode 是库级持久属性，不能在事务内执行；重复设置返回 wal，幂等。
        ExecutePragma(connection, "PRAGMA journal_mode=WAL;");

        var userVersion = GetUserVersion(connection);
        if (userVersion >= CurrentVersion)
        {
            return;
        }

        if (userVersion == 0)
        {
            RunInTransaction(connection, DdlV1);
            userVersion = 1;
        }

        if (userVersion < 2)
        {
            // v2：urls 补首次入库时间；捷径表列对齐 Core ShortcutEntry（沿用 S2 表名，重建列）。
            RunInTransaction(connection, DdlV2);
            userVersion = 2;
        }

        SetUserVersion(connection, (int)userVersion);
    }

    private static void RunInTransaction(SqliteConnection connection, string sql)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static long GetUserVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return (long)command.ExecuteScalar()!;
    }

    private static void SetUserVersion(SqliteConnection connection, int version)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA user_version={version};";
        command.ExecuteNonQuery();
    }

    private static void ExecutePragma(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private const string DdlV1 = @"
CREATE TABLE IF NOT EXISTS urls (
    id INTEGER PRIMARY KEY,
    url TEXT NOT NULL UNIQUE,
    title TEXT,
    visit_count INTEGER NOT NULL DEFAULT 0,
    typed_count INTEGER NOT NULL DEFAULT 0,
    last_visit_time INTEGER NOT NULL DEFAULT 0,
    hidden INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS visits (
    id INTEGER PRIMARY KEY,
    url_id INTEGER NOT NULL REFERENCES urls(id),
    visit_time INTEGER NOT NULL,
    from_visit INTEGER
);

CREATE TABLE IF NOT EXISTS downloads (
    id INTEGER PRIMARY KEY,
    target_path TEXT,
    url TEXT,
    start_time INTEGER,
    end_time INTEGER,
    total_bytes INTEGER,
    received_bytes INTEGER,
    state INTEGER
);

CREATE TABLE IF NOT EXISTS bookmarks (
    id TEXT PRIMARY KEY,
    parent_id TEXT,
    type INTEGER NOT NULL,
    name TEXT,
    url TEXT,
    position INTEGER NOT NULL DEFAULT 0,
    date_added INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS omni_shortcuts (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL UNIQUE,
    keyword TEXT UNIQUE,
    url_template TEXT,
    content TEXT,
    update_count INTEGER NOT NULL DEFAULT 0
);";

    private const string DdlV2 = @"
ALTER TABLE urls ADD COLUMN created_time INTEGER NOT NULL DEFAULT 0;

DROP TABLE IF EXISTS omni_shortcuts;
CREATE TABLE omni_shortcuts (
    id TEXT PRIMARY KEY,
    text TEXT NOT NULL UNIQUE COLLATE NOCASE,
    fill_into_edit TEXT,
    url TEXT,
    contents TEXT,
    description TEXT,
    transition INTEGER NOT NULL DEFAULT 0,
    keyword TEXT,
    last_access_time INTEGER NOT NULL DEFAULT 0,
    number_of_hits INTEGER NOT NULL DEFAULT 0
);";
}
