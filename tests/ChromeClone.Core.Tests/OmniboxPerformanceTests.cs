using System.Diagnostics;
using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Omnibox;
using ChromeClone.Core.Shortcuts;
using Xunit;
using Xunit.Abstractions;

namespace ChromeClone.Core.Tests;

/// <summary>
/// DoD#4：1000 条历史规模下，单次地址栏查询的中位数延迟必须小于 50ms。
/// 用内存假仓储避免磁盘噪声，Stopwatch 计时，warmup 后测 11 次取中位数。
/// </summary>
public class OmniboxPerformanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private readonly ITestOutputHelper _output;

    public OmniboxPerformanceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Query_With1000HistoryEntries_MedianLatencyUnder50Ms()
    {
        const int scale = 1000;
        var history = new List<HistoryEntry>(scale);
        for (var i = 0; i < scale; i++)
        {
            history.Add(new HistoryEntry
            {
                // host 与 URL 均含 "site"，保证查询 "site" 命中全部 1000 条（最坏情况）。
                // 竞争项统一只访问 1 次：DoD#2 的前提是目标站点（≥3 次）对低频项的确定性领先。
                Url = $"https://site{i}.example.com/path/{i}",
                Title = $"Site {i}",
                VisitCount = 1,
                TypedCount = 0,
                LastVisitTime = Now.AddMinutes(-i),
                CreatedTime = Now.AddDays(-30),
            });
        }

        // 目标项：同前缀 + 访问 3 次，按 DoD#2 必须排第一。
        var target = new HistoryEntry
        {
            Url = "https://sitetarget.example.com/",
            Title = "Site Target",
            VisitCount = 3,
            TypedCount = 1,
            LastVisitTime = Now,
            CreatedTime = Now,
        };
        history.Add(target);

        var engine = new OmniboxEngine(
            new PerfHistoryRepository(history),
            new PerfBookmarkRepository(),
            new PerfShortcutRepository(),
            clock: () => Now);

        // warmup：预热 JIT 与内部路径，不计入测量。
        _ = engine.Query("site");

        const int iterations = 11;
        var samples = new double[iterations];
        for (var i = 0; i < iterations; i++)
        {
            var sw = Stopwatch.StartNew();
            var results = engine.Query("site");
            sw.Stop();
            // 亚毫秒级，用 ticks 换算毫秒，避免 ElapsedMilliseconds 取整为 0。
            samples[i] = sw.Elapsed.TotalMilliseconds;

            // 联动断言：1000 条竞争项下，访问 3 次的目标项确定性第一。
            Assert.Equal(target.Url, results[0].DestinationUrl);
        }

        Array.Sort(samples);
        var medianMs = samples[iterations / 2];
        _output.WriteLine(
            $"DoD#4 实测：1000 条历史，11 次查询中位延迟 = {medianMs:F4}ms（阈值 50ms），样本(ms) = [{string.Join(",", samples.Select(s => s.ToString("F4")))}]");

        Assert.True(
            medianMs < 50,
            $"1000 条历史下查询中位延迟 {medianMs:F4}ms 超过 DoD#4 的 50ms 上限。");
    }

    private sealed class PerfHistoryRepository : IHistoryRepository
    {
        private readonly List<HistoryEntry> _items;

        public PerfHistoryRepository(List<HistoryEntry> items) => _items = items;

        public IReadOnlyList<HistoryEntry> GetAll() => _items;

        public HistoryEntry? Find(string normalizedUrl) => null;

        public void Upsert(HistoryEntry entry) { }

        public bool Delete(string normalizedUrl) => false;

        public void Flush() { }

        public bool IsDirty => false;
    }

    private sealed class PerfBookmarkRepository : IBookmarkRepository
    {
        public IReadOnlyList<BookmarkEntry> GetAll() => Array.Empty<BookmarkEntry>();

        public bool Exists(string normalizedUrl) => false;

        public void Upsert(BookmarkEntry entry) { }

        public bool Delete(string id) => false;

        public void Flush() { }

        public bool IsDirty => false;
    }

    private sealed class PerfShortcutRepository : IShortcutRepository
    {
        public IReadOnlyList<ShortcutEntry> GetAll() => Array.Empty<ShortcutEntry>();

        public ShortcutEntry? Find(string text) => null;

        public void Upsert(ShortcutEntry entry) { }

        public bool Delete(string text) => false;

        public void Flush() { }

        public bool IsDirty => false;
    }
}
