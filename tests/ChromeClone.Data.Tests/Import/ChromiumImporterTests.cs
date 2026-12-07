using ChromeClone.Core.Bookmarks;
using ChromeClone.Data.Import;
using ChromeClone.Data.Tests;
using Microsoft.Data.Sqlite;
using Xunit;

namespace ChromeClone.Data.Tests.Import;

public class ChromiumImporterTests : SqliteTestBase
{
    private ChromiumImporter CreateSut() => new(ConnectionString);

    private ChromiumProfileLocator.ChromiumProfile Profile(ChromiumFixture fixture)
        => new("Fixture", fixture.ProfileDirectory);

    [Fact]
    public async Task Import_History_ImportsGoodRowsAndSkipsBrokenAndOrphanRows()
    {
        using var fixture = new ChromiumFixture();
        var goodCount = fixture.BuildHistory();
        var sut = CreateSut();

        var result = await sut.ImportAsync(Profile(fixture));

        Assert.True(result.HistoryProcessed);
        Assert.Equal(goodCount, result.UrlsImported);
        Assert.Equal(goodCount, result.VisitsImported);
        // 1 个空 url 坏行 + 1 个孤儿 visit。
        Assert.Equal(2, result.Skipped);

        using var verify = new SqliteConnection(ConnectionString);
        verify.Open();
        Assert.Equal(goodCount, CountTable(verify, "urls"));
        Assert.Equal(goodCount, CountTable(verify, "visits"));
    }

    [Fact]
    public async Task Import_History_ConvertsChromiumTimestampCorrectly()
    {
        using var fixture = new ChromiumFixture();
        fixture.BuildHistory(goodUrlCount: 1);
        var sut = CreateSut();

        await sut.ImportAsync(Profile(fixture));

        using var verify = new SqliteConnection(ConnectionString);
        verify.Open();
        using var command = verify.CreateCommand();
        command.CommandText = "SELECT last_visit_time FROM urls WHERE id = 1;";
        var storedMs = (long)command.ExecuteScalar()!;

        var expected = new DateTimeOffset(
            ChromeClone.Core.Data.ChromiumTime.FromChromiumMicroseconds(
                ChromiumFixture.SampleChromiumUs + 1)).ToUnixTimeMilliseconds();
        Assert.Equal(expected, storedMs);
    }

    [Fact]
    public async Task Import_History_SucceedsWhenSourceFileIsLockedWithSharedRead()
    {
        using var fixture = new ChromiumFixture();
        fixture.BuildHistory(goodUrlCount: 3);
        var sut = CreateSut();

        // 模拟 Edge 运行时独占：以 FileShare.ReadWrite 持有源文件句柄。
        using var lockHandle = new FileStream(
            fixture.HistoryPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        var result = await sut.ImportAsync(Profile(fixture));

        Assert.Equal(3, result.UrlsImported);
    }

    [Fact]
    public async Task Import_Bookmarks_RebuildsTreeWithParentPositionAndTypeForAllNodes()
    {
        using var fixture = new ChromiumFixture();
        var (urlCount, folderCount) = fixture.BuildBookmarks();
        var sut = CreateSut();

        var result = await sut.ImportAsync(Profile(fixture));

        Assert.True(result.BookmarksProcessed);
        Assert.Equal(urlCount + folderCount, result.BookmarksImported);

        var rows = ReadBookmarks();
        Assert.Equal(urlCount, rows.Count(r => r.Type == BookmarkNodeType.Url));
        Assert.Equal(folderCount, rows.Count(r => r.Type == BookmarkNodeType.Folder));

        // 非标准根 workspaces_v2 的 5 个 url 必须被忽略。
        Assert.DoesNotContain(rows, r => r.Title == "Mark 100");
        Assert.All(rows, r => Assert.DoesNotContain(r.Id, "root-ws"));

        // 三棵标准根作为顶层文件夹存在，ParentId 为空。
        foreach (var rootId in new[] { "root-bar", "root-other", "root-synced" })
        {
            var root = Assert.Single(rows, r => r.Id == rootId);
            Assert.Equal(BookmarkNodeType.Folder, root.Type);
            Assert.Null(root.ParentId);
        }

        // 逐节点验证 bookmark_bar 第一个子节点的层级与位置（DoD#1 抽样）。
        var firstChild = Assert.Single(rows, r => r.Id == "bm-1");
        Assert.Equal("root-bar", firstChild.ParentId);
        Assert.Equal(0, firstChild.Position);
        Assert.Equal(BookmarkNodeType.Url, firstChild.Type);
        Assert.Equal("https://bookmark.example/1", firstChild.Url);

        // 嵌套文件夹挂在 bookmark_bar 下，其两个子节点 ParentId 指向它。
        var nested = Assert.Single(rows, r => r.Id == "folder-nested");
        Assert.Equal("root-bar", nested.ParentId);
        Assert.Equal(BookmarkNodeType.Folder, nested.Type);
        var nestedChildren = rows.Where(r => r.ParentId == "folder-nested").ToList();
        Assert.Equal(2, nestedChildren.Count);
        Assert.Equal(new[] { 0, 1 }, nestedChildren.Select(c => c.Position).OrderBy(p => p));
    }

    [Fact]
    public async Task Import_Twice_IsIdempotentAndDoesNotDoubleRows()
    {
        using var fixture = new ChromiumFixture();
        fixture.BuildHistory(goodUrlCount: 5);
        fixture.BuildBookmarks();
        var sut = CreateSut();

        await sut.ImportAsync(Profile(fixture));
        var second = await sut.ImportAsync(Profile(fixture));

        Assert.Equal(5, second.UrlsImported);
        using var verify = new SqliteConnection(ConnectionString);
        verify.Open();
        Assert.Equal(5, CountTable(verify, "urls"));
        Assert.Equal(5, CountTable(verify, "visits"));
        Assert.Equal(second.BookmarksImported, CountTable(verify, "bookmarks"));
    }

    [Fact]
    public async Task Import_MissingFiles_DoesNotThrowAndReportsNothingProcessed()
    {
        using var fixture = new ChromiumFixture(); // 不生成任何文件
        var sut = CreateSut();

        var result = await sut.ImportAsync(Profile(fixture));

        Assert.False(result.HistoryProcessed);
        Assert.False(result.BookmarksProcessed);
        Assert.Equal(0, result.UrlsImported);
    }

    [Fact]
    public async Task Import_Cancelled_ThrowsOperationCanceledException()
    {
        using var fixture = new ChromiumFixture();
        fixture.BuildHistory(goodUrlCount: 20);
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.ImportAsync(Profile(fixture), cancellationToken: cts.Token));
    }

    [Fact]
    public async Task Import_ReportsProgress_FractionsBetweenZeroAndOne()
    {
        using var fixture = new ChromiumFixture();
        fixture.BuildHistory(goodUrlCount: 10);
        var sut = CreateSut();
        var reports = new List<ImportProgress>();
        var progress = new Progress<ImportProgress>(reports.Add);

        await sut.ImportAsync(Profile(fixture), progress);

        Assert.NotEmpty(reports);
        Assert.All(reports, p => Assert.InRange(p.Fraction, 0.0, 1.0));
    }

    private static int CountTable(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private List<BookmarkRow> ReadBookmarks()
    {
        var result = new List<BookmarkRow>();
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, parent_id, type, name, url, position FROM bookmarks;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var parentOrdinal = reader.GetOrdinal("parent_id");
            var urlOrdinal = reader.GetOrdinal("url");
            result.Add(new BookmarkRow
            {
                Id = reader.GetString(reader.GetOrdinal("id")),
                ParentId = reader.IsDBNull(parentOrdinal) ? null : reader.GetString(parentOrdinal),
                Type = (BookmarkNodeType)reader.GetInt32(reader.GetOrdinal("type")),
                Title = reader.GetString(reader.GetOrdinal("name")),
                Url = reader.IsDBNull(urlOrdinal) ? string.Empty : reader.GetString(urlOrdinal),
                Position = reader.GetInt32(reader.GetOrdinal("position")),
            });
        }

        return result;
    }

    private sealed class BookmarkRow
    {
        public string Id { get; init; } = string.Empty;
        public string? ParentId { get; init; }
        public BookmarkNodeType Type { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Url { get; init; } = string.Empty;
        public int Position { get; init; }
    }
}
