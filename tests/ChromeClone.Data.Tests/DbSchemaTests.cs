using ChromeClone.Data.Schema;
using Microsoft.Data.Sqlite;
using Xunit;

namespace ChromeClone.Data.Tests;

public class DbSchemaTests : IDisposable
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    public DbSchemaTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"chromeclone-schema-{Guid.NewGuid():N}.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();
    }

    [Fact]
    public void Initialize_FreshDatabase_CreatesAllFiveTablesWithExpectedColumns()
    {
        DbSchema.Initialize(_connectionString);

        var columns = ReadTableColumns();

        Assert.Equal(
            new[] { "id", "url", "title", "visit_count", "typed_count", "last_visit_time", "hidden", "created_time" },
            columns["urls"]);
        Assert.Equal(new[] { "id", "url_id", "visit_time", "from_visit" }, columns["visits"]);
        Assert.Equal(
            new[] { "id", "target_path", "url", "start_time", "end_time", "total_bytes", "received_bytes", "state" },
            columns["downloads"]);
        Assert.Equal(
            new[] { "id", "parent_id", "type", "name", "url", "position", "date_added" },
            columns["bookmarks"]);
        Assert.Equal(
            new[] { "id", "text", "fill_into_edit", "url", "contents", "description", "transition", "keyword", "last_access_time", "number_of_hits" },
            columns["omni_shortcuts"]);
    }

    [Fact]
    public void Initialize_FreshDatabase_SetsUserVersionToCurrent()
    {
        DbSchema.Initialize(_connectionString);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var version = (long)command.ExecuteScalar()!;

        Assert.Equal(DbSchema.CurrentVersion, version);
    }

    [Fact]
    public void Initialize_SecondRun_IsIdempotentAndKeepsVersion()
    {
        DbSchema.Initialize(_connectionString);
        var ex = Record.Exception(() => DbSchema.Initialize(_connectionString));

        Assert.Null(ex);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var version = (long)command.ExecuteScalar()!;
        Assert.Equal(DbSchema.CurrentVersion, version);
    }

    [Fact]
    public void Initialize_EnablesWalJournalMode()
    {
        DbSchema.Initialize(_connectionString);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        var mode = (string)command.ExecuteScalar()!;

        Assert.Equal("wal", mode, ignoreCase: true);
    }

    [Fact]
    public void Initialize_LegacyV1Database_MigratesToV2WithCreatedTime()
    {
        // 手工造一个 v1 形态的旧库：urls 无 created_time、捷径表为 v1 列、user_version=1。
        using (var connection = new SqliteConnection(_connectionString))
        {
            connection.Open();
            using (var setup = connection.CreateCommand())
            {
                setup.CommandText = @"
CREATE TABLE urls (
    id INTEGER PRIMARY KEY, url TEXT NOT NULL UNIQUE, title TEXT,
    visit_count INTEGER NOT NULL DEFAULT 0, typed_count INTEGER NOT NULL DEFAULT 0,
    last_visit_time INTEGER NOT NULL DEFAULT 0, hidden INTEGER NOT NULL DEFAULT 0
);
PRAGMA user_version=1;";
                setup.ExecuteNonQuery();
            }
        }

        DbSchema.Initialize(_connectionString);

        using var migrated = new SqliteConnection(_connectionString);
        migrated.Open();
        var urlsColumns = TableColumns(migrated, "urls");
        Assert.Contains("created_time", urlsColumns);

        using var versionCommand = migrated.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        Assert.Equal(DbSchema.CurrentVersion, (long)versionCommand.ExecuteScalar()!);
    }

    private static string[] TableColumns(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table});";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(reader.GetOrdinal("name")));
        }

        return names.ToArray();
    }

    private Dictionary<string, string[]> ReadTableColumns()
    {
        var expected = new[] { "urls", "visits", "downloads", "bookmarks", "omni_shortcuts" };
        var result = new Dictionary<string, string[]>();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        foreach (var table in expected)
        {
            result[table] = TableColumns(connection, table);
        }

        return result;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        GC.SuppressFinalize(this);
    }
}
