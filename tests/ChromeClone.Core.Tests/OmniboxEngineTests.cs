using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Omnibox;
using ChromeClone.Core.Shortcuts;
using Xunit;

namespace ChromeClone.Core.Tests;

public class OmniboxEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private static HistoryEntry History(string url, string title, int visits = 1, int typed = 0)
        => new()
        {
            Url = url,
            Title = title,
            VisitCount = visits,
            TypedCount = typed,
            LastVisitTime = Now,
            CreatedTime = Now,
        };

    private static BookmarkEntry Bookmark(string url, string title)
        => new() { Id = Guid.NewGuid().ToString("N"), Url = url, Title = title, CreatedTime = Now };

    private static ShortcutEntry Shortcut(string text, string url, int hits, string? fill = null)
        => new()
        {
            Text = text,
            Url = url,
            FillIntoEdit = fill ?? url,
            Contents = url,
            Description = url,
            NumberOfHits = hits,
            LastAccessTime = Now,
        };

    private static OmniboxEngine CreateEngine(
        List<HistoryEntry>? history = null,
        List<BookmarkEntry>? bookmarks = null,
        List<ShortcutEntry>? shortcuts = null)
        => new(
            new FakeHistoryRepository(history ?? new List<HistoryEntry>()),
            new FakeBookmarkRepository(bookmarks ?? new List<BookmarkEntry>()),
            new FakeShortcutRepository(shortcuts ?? new List<ShortcutEntry>()),
            clock: () => Now);

    [Fact]
    public void Query_DomainPrefix_HighVisitHistoryRanksFirst()
    {
        // DoD#2：同站点访问 3 次的历史项，输入域名前缀时确定性排第一。
        var engine = CreateEngine(
            history: new List<HistoryEntry>
            {
                History("https://exams.io/", "Exams Portal", visits: 1),
                History("https://example.com/", "Example Domain", visits: 3),
            });

        var first = engine.Query("exa")[0];
        var secondRun = engine.Query("exa")[0];

        Assert.Equal("https://example.com/", first.DestinationUrl);
        Assert.Equal(SuggestionType.History, first.Type);
        // 固定 clock + 确定性 tie-break，两次查询结果必须完全一致。
        Assert.Equal(first.DestinationUrl, secondRun.DestinationUrl);
    }

    [Fact]
    public void Query_PrefixMatch_BeatsContainsMatchEvenWithFewerVisits()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry>
            {
                History("https://myprefix.io/", "Contains Host", visits: 5),
                History("https://prefix.io/", "Prefix Host", visits: 1),
            });

        var results = engine.Query("pref");

        Assert.Equal("https://prefix.io/", results[0].DestinationUrl);
        Assert.Equal(MatchMode.Prefix, results[0].Match);
        Assert.Equal(MatchMode.Contains, results[1].Match);
    }

    [Fact]
    public void Query_RespectsHistoryGroupLimit()
    {
        var history = Enumerable.Range(1, 7)
            .Select(i => History($"https://site{i}.example.com/", $"Site {i}"))
            .ToList();
        var engine = CreateEngine(history: history);

        var results = engine.Query("site");

        Assert.Equal(OmniboxOptions.Default.MaxHistory, results.Count);
        Assert.All(results, s => Assert.Equal(SuggestionType.History, s.Type));
    }

    [Fact]
    public void Query_EmptyInput_ReturnsTopSitesLimitedAndOrderedByVisits()
    {
        var history = Enumerable.Range(1, 10)
            .Select(i => History($"https://top{i}.example.com/", $"Top {i}", visits: i))
            .ToList();
        var engine = CreateEngine(history: history);

        var results = engine.Query("   ");

        Assert.Equal(OmniboxOptions.Default.EmptyInputTopSites, results.Count);
        Assert.All(results, s => Assert.Equal(MatchMode.None, s.Match));
        // visits=10 的 top10 排第一。
        Assert.Equal("https://top10.example.com/", results[0].DestinationUrl);
    }

    [Fact]
    public void Query_DeduplicatesAcrossGroups_KeepingStrongestAndBookmarkFlag()
    {
        const string url = "https://dup.com/";
        var engine = CreateEngine(
            history: new List<HistoryEntry> { History(url, "Dup", visits: 1) },
            bookmarks: new List<BookmarkEntry> { Bookmark(url, "Dup Bookmark") },
            shortcuts: new List<ShortcutEntry> { Shortcut("dup", url, hits: 1) });

        var results = engine.Query("dup");

        Assert.Single(results);
        // 捷径组基值最高，胜出；同 URL 的书签标记合并保留。
        Assert.Equal(SuggestionType.Shortcut, results[0].Type);
        Assert.True(results[0].IsBookmarked);
    }

    [Fact]
    public void Query_ExcludesHiddenHistory()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry>
            {
                new()
                {
                    Url = "https://hidden.example.com/",
                    Title = "Hidden",
                    VisitCount = 9,
                    LastVisitTime = Now,
                    CreatedTime = Now,
                    Hidden = true,
                },
            });

        Assert.Empty(engine.Query("hidden"));
        Assert.Empty(engine.Query(string.Empty));
    }

    [Fact]
    public void Query_TieBreak_IsDeterministicByDisplayTextOrdinal()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry>
            {
                History("https://xnews1.com/", "Zeta News", visits: 1),
                History("https://anews2.com/", "Alpha News", visits: 1),
            });

        var results = engine.Query("news");

        Assert.Equal(2, results.Count);
        Assert.Equal("Alpha News", results[0].DisplayText);
        Assert.Equal("Zeta News", results[1].DisplayText);
    }

    [Fact]
    public void Query_ExactHostMatch_ReceivesBonusAndRanksFirst()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry>
            {
                History("https://news.com.au/", "AU News", visits: 1),
                History("https://news.com/", "News", visits: 1),
            });

        var results = engine.Query("news.com");

        Assert.Equal("https://news.com/", results[0].DestinationUrl);
        Assert.Equal(300d, results[0].Score - results[1].Score, precision: 5);
    }

    [Fact]
    public void Query_HigherShortcutHits_RankFirst()
    {
        var engine = CreateEngine(
            shortcuts: new List<ShortcutEntry>
            {
                Shortcut("go", "https://go-low.example.com/", hits: 1),
                Shortcut("go", "https://go-high.example.com/", hits: 5),
            });

        var results = engine.Query("go");

        Assert.Equal("https://go-high.example.com/", results[0].DestinationUrl);
    }

    [Fact]
    public void Query_SetsCanDeletePerGroup()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry> { History("https://hist.flags.example.com/", "H", visits: 1) },
            bookmarks: new List<BookmarkEntry> { Bookmark("https://bm.flags.example.com/", "B") },
            shortcuts: new List<ShortcutEntry> { Shortcut("flags-sc", "https://sc.flags.example.com/", hits: 1) });

        var results = engine.Query("flags");
        var byType = results.ToDictionary(s => s.Type);

        Assert.True(byType[SuggestionType.History].CanDelete);
        Assert.True(byType[SuggestionType.Shortcut].CanDelete);
        Assert.False(byType[SuggestionType.Bookmark].CanDelete);
    }

    [Fact]
    public void Query_NoMatch_ReturnsEmpty()
    {
        var engine = CreateEngine(
            history: new List<HistoryEntry> { History("https://example.com/", "Example") });

        Assert.Empty(engine.Query("zzzz-no-such-token"));
    }

    [Fact]
    public void Query_MatchMode_PrefixAndContains()
    {
        var prefixEngine = CreateEngine(
            history: new List<HistoryEntry> { History("https://example.com/", "Example") });
        Assert.Equal(MatchMode.Prefix, prefixEngine.Query("example")[0].Match);

        // "ample" 既不是 host/url/title 的前缀，仅以包含形式命中 → Contains。
        var containsEngine = CreateEngine(
            history: new List<HistoryEntry> { History("https://www.example.com/", "Example") });
        Assert.Equal(MatchMode.Contains, containsEngine.Query("ample")[0].Match);
    }

    private sealed class FakeHistoryRepository : IHistoryRepository
    {
        private readonly List<HistoryEntry> _items;

        public FakeHistoryRepository(List<HistoryEntry> items) => _items = items;

        public IReadOnlyList<HistoryEntry> GetAll() => _items;

        public HistoryEntry? Find(string normalizedUrl)
            => _items.FirstOrDefault(e =>
                string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase));

        public void Upsert(HistoryEntry entry) => _items.Add(entry);

        public bool Delete(string normalizedUrl)
            => _items.RemoveAll(e =>
                string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)) > 0;

        public void Flush() { }

        public bool IsDirty => false;
    }

    private sealed class FakeBookmarkRepository : IBookmarkRepository
    {
        private readonly List<BookmarkEntry> _items;

        public FakeBookmarkRepository(List<BookmarkEntry> items) => _items = items;

        public IReadOnlyList<BookmarkEntry> GetAll() => _items;

        public bool Exists(string normalizedUrl)
            => _items.Any(e =>
                string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase));

        public void Upsert(BookmarkEntry entry) => _items.Add(entry);

        public bool Delete(string id) => _items.RemoveAll(e => e.Id == id) > 0;

        public void Flush() { }

        public bool IsDirty => false;
    }

    private sealed class FakeShortcutRepository : IShortcutRepository
    {
        private readonly List<ShortcutEntry> _items;

        public FakeShortcutRepository(List<ShortcutEntry> items) => _items = items;

        public IReadOnlyList<ShortcutEntry> GetAll() => _items;

        public ShortcutEntry? Find(string text)
            => _items.FirstOrDefault(e =>
                string.Equals(e.Text, text, StringComparison.OrdinalIgnoreCase));

        public void Upsert(ShortcutEntry entry) => _items.Add(entry);

        public bool Delete(string text)
            => _items.RemoveAll(e =>
                string.Equals(e.Text, text, StringComparison.OrdinalIgnoreCase)) > 0;

        public void Flush() { }

        public bool IsDirty => false;
    }
}
