using Microsoft.Data.Sqlite;
using Xunit;

namespace ChromeClone.Data.Tests;

/// <summary>
/// 每个测试类一个独立临时 SQLite 文件；Dispose 时清连接池并删除 db/wal/shm，
/// 避免文件占用与测试间串数据。
/// </summary>
public abstract class SqliteTestBase : IDisposable
{
    protected string DatabasePath { get; }
    protected string ConnectionString { get; }

    protected SqliteTestBase()
    {
        DatabasePath = Path.Combine(Path.GetTempPath(), $"chromeclone-data-{Guid.NewGuid():N}.db");
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { DatabasePath, DatabasePath + "-wal", DatabasePath + "-shm" })
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        GC.SuppressFinalize(this);
    }
}
