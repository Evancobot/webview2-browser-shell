using System.Diagnostics;
using ChromeClone.Core.History;
using ChromeClone.Data.History;
using Xunit;
using Xunit.Abstractions;

namespace ChromeClone.Data.Tests;

/// <summary>
/// DoD#4 的 SQLite 层证据：1000 条历史写入在保守阈值内；16MB 量级（≥5000 行）库上
/// 单次仓储查询中位延迟远低于 50ms。Stopwatch 计时、warmup 后取中位数，风格对齐 M2。
/// </summary>
[Trait("Category", "Performance")]
public class SqlitePerformanceTests : SqliteTestBase
{
    private readonly ITestOutputHelper _output;

    public SqlitePerformanceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Upsert_OneThousandHistoryEntries_CompletesWellUnderTwoSeconds()
    {
        var sut = new SqliteHistoryRepository(ConnectionString, capacity: 100_000);

        // warmup 一次，预热 JIT/连接池，不计入测量。
        sut.Upsert(MakeEntry(0));

        var sw = Stopwatch.StartNew();
        for (var i = 1; i <= 1000; i++)
        {
            sut.Upsert(MakeEntry(i));
        }

        sw.Stop();
        _output.WriteLine($"DoD#4 写入实测：1000 条历史 upsert 总耗时 = {sw.Elapsed.TotalMilliseconds:F2}ms（阈值 2000ms）");

        Assert.Equal(1001, sut.GetAll().Count);
        Assert.True(sw.Elapsed.TotalMilliseconds < 2000,
            $"1000 条写入耗时 {sw.Elapsed.TotalMilliseconds:F2}ms 超过 2000ms 保守上限。");
    }

    [Fact]
    public void Query_OnFiveThousandRowDatabase_MedianLatencyUnder50Ms()
    {
        // 16MB 量级：合成 5000 行（对齐真机 urls=5059 的规模）。
        const int scale = 5000;
        var sut = new SqliteHistoryRepository(ConnectionString, capacity: 100_000);
        for (var i = 0; i < scale; i++)
        {
            sut.Upsert(MakeEntry(i));
        }

        // warmup：预热连接池与查询计划。
        _ = sut.Find(Normalized(2500));
        _ = sut.GetAll();

        const int iterations = 11;
        var findSamples = new double[iterations];
        var getAllSamples = new double[iterations];

        for (var i = 0; i < iterations; i++)
        {
            var key = Normalized((i * 499) % scale);

            var swFind = Stopwatch.StartNew();
            _ = sut.Find(key);
            swFind.Stop();
            findSamples[i] = swFind.Elapsed.TotalMilliseconds;

            var swAll = Stopwatch.StartNew();
            _ = sut.GetAll();
            swAll.Stop();
            getAllSamples[i] = swAll.Elapsed.TotalMilliseconds;
        }

        var findMedian = Median(findSamples);
        var getAllMedian = Median(getAllSamples);
        _output.WriteLine(
            $"DoD#4 查询实测：{scale} 行库，Find 中位 = {findMedian:F4}ms，GetAll 中位 = {getAllMedian:F4}ms（阈值 50ms）");

        Assert.True(findMedian < 50, $"Find 中位延迟 {findMedian:F4}ms 超过 50ms。");
        Assert.True(getAllMedian < 50, $"GetAll 中位延迟 {getAllMedian:F4}ms 超过 50ms。");
    }

    private static HistoryEntry MakeEntry(int i) => new()
    {
        Url = $"https://perf{i}.example.com/path/{i}",
        Title = $"Perf {i}",
        VisitCount = i % 7,
        TypedCount = i % 3,
        LastVisitTime = DateTimeOffset.UtcNow.AddMinutes(-i),
        CreatedTime = DateTimeOffset.UtcNow.AddDays(-30),
    };

    private static string Normalized(int i) => $"https://perf{i}.example.com/path/{i}";

    private static double Median(double[] samples)
    {
        var sorted = samples.OrderBy(x => x).ToArray();
        return sorted[sorted.Length / 2];
    }
}
