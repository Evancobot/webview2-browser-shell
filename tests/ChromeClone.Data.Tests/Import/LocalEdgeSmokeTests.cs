using ChromeClone.Data.Import;
using ChromeClone.Data.Tests;
using Microsoft.Data.Sqlite;
using Xunit;

namespace ChromeClone.Data.Tests.Import;

/// <summary>
/// 真机冒烟：只读复制本机 Edge History 到临时文件后导入，绝不打开/写源库。
/// 找不到 Edge 配置则跳过（CI/无 Edge 环境不红）。用 Trait 与确定性单测区分，
/// 层级正确性以合成夹具 ChromiumImporterTests 为准（真机书签仅个位数）。
/// </summary>
[Trait("Category", "LocalEdgeSmoke")]
public class LocalEdgeSmokeTests : SqliteTestBase
{
    [Fact]
    public async Task Import_RealEdgeHistory_ImportsAtExpectedScale_AndDownloadsTableIsCountable()
    {
        var profile = ChromiumProfileLocator.LocateAvailable().FirstOrDefault();
        if (profile is null || !File.Exists(profile.HistoryPath))
        {
            // 无 Edge/Chrome 环境：跳过而非失败。
            Assert.True(true, "No local Chromium profile found; smoke test skipped.");
            return;
        }

        var sut = new ChromiumImporter(ConnectionString);
        var result = await sut.ImportAsync(profile);

        Assert.True(result.HistoryProcessed);
        // 计划实测基线：urls 5059、visits 9430（用户继续使用后只增不减，给保守下限）。
        Assert.True(result.UrlsImported >= 1000,
            $"Expected a large real history, got {result.UrlsImported}");
        Assert.True(result.VisitsImported >= 1000,
            $"Expected a large real visit log, got {result.VisitsImported}");

        // 输出实测规模作为 DoD 证据（不导出任何 url/标题内容）。
        Console.WriteLine($"Edge smoke scale: {result}");

        using var verify = new SqliteConnection(ConnectionString);
        verify.Open();

        Assert.Equal(result.UrlsImported, CountTable(verify, "urls"));
        Assert.Equal(result.VisitsImported, CountTable(verify, "visits"));

        // downloads 仅建表（M5 才实现功能），必须可查询且当前为 0 行（导入器不写它）。
        var downloads = CountTable(verify, "downloads");
        Assert.Equal(0, downloads);

        // 临时副本必须已被导入器清理（不含任何残留 chromeclone-import 文件）。
        var leftovers = Directory.GetFiles(Path.GetTempPath(), "chromeclone-import-*");
        Assert.Empty(leftovers);
    }

    private static int CountTable(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table};";
        return Convert.ToInt32(command.ExecuteScalar());
    }
}
