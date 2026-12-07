using System.IO;
using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Omnibox;
using ChromeClone.Core.Search;
using ChromeClone.Core.Shortcuts;
using Xunit;

namespace ChromeClone.Core.Tests;

public class OmniboxServiceAsyncTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private readonly string _dir;
    private readonly JsonHistoryRepository _historyRepo;
    private readonly JsonShortcutRepository _shortcutRepo;
    private readonly HistoryService _historyService;
    private readonly OmniboxEngine _engine;

    public OmniboxServiceAsyncTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "chromeclone-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _historyRepo = new JsonHistoryRepository(Path.Combine(_dir, "history.json"));
        _shortcutRepo = new JsonShortcutRepository(Path.Combine(_dir, "shortcuts.json"));
        _historyService = new HistoryService(_historyRepo, () => Now);
        _engine = new OmniboxEngine(
            _historyRepo,
            new JsonBookmarkRepository(Path.Combine(_dir, "bookmarks.json")),
            _shortcutRepo,
            clock: () => Now);
    }

    private OmniboxService CreateService(ISearchSuggestionService? remote = null, TimeSpan? timeout = null)
        => new(
            _engine,
            _shortcutRepo,
            _historyService,
            SearchEngine.Bing,
            remote,
            clock: () => Now,
            remoteTimeout: timeout ?? TimeSpan.FromMilliseconds(500));

    private OmniboxSuggestion LocalSuggestion(string url, SuggestionType type = SuggestionType.History)
        => new()
        {
            Type = type,
            Match = MatchMode.Prefix,
            DisplayText = url,
            Description = url,
            DestinationUrl = url,
            FillIntoEdit = url,
            Score = 1000,
            CanDelete = type != SuggestionType.Bookmark && type != SuggestionType.Search,
            IsBookmarked = false,
        };

    [Fact]
    public async Task QueryWithRemote_NoRemoteService_ReturnsLocalOnly()
    {
        var sut = CreateService(remote: null);
        _historyService.RecordVisit("https://example.com/", "Example", PageTransition.Link);

        var result = await sut.QueryWithRemoteAsync("exa");

        Assert.Equal("exa", result.Query);
        Assert.All(result.Suggestions, s => Assert.NotEqual(SuggestionType.Search, s.Type));
    }

    [Fact]
    public async Task QueryWithRemote_MergesRemoteSuggestionsAfterLocal()
    {
        var sut = CreateService(new FakeSearchSuggestionService(["alpha", "beta"]));
        _historyService.RecordVisit("https://example.com/", "Example", PageTransition.Link);

        var result = await sut.QueryWithRemoteAsync("exa");

        Assert.Contains(result.Suggestions, s => s.Type == SuggestionType.Search);
        Assert.Equal(2, result.Suggestions.Count(s => s.Type == SuggestionType.Search));
        // 本地历史排在在线联想之前。
        Assert.Equal(SuggestionType.History, result.Suggestions[0].Type);
        var searchItem = result.Suggestions.First(s => s.Type == SuggestionType.Search);
        Assert.Equal(SearchEngine.Bing.BuildUrl("alpha"), searchItem.DestinationUrl);
        Assert.False(searchItem.CanDelete);
    }

    [Fact]
    public async Task QueryWithRemote_DeduplicatesRemoteAgainstLocalByNormalizedUrl()
    {
        // 预置一条历史，其 URL 恰为远程联想词 "dup" 构造出的 Bing 搜索 URL；
        // 合并时该远程词必须被按归一化 URL 去重，只保留本地项。
        var sharedUrl = SearchEngine.Bing.BuildUrl("dup");
        _historyService.RecordVisit(sharedUrl, "Dup", PageTransition.Link);
        var sut = CreateService(new FakeSearchSuggestionService(["dup", "other"]));

        var result = await sut.QueryWithRemoteAsync("du");

        Assert.DoesNotContain(result.Suggestions, s =>
            s.Type == SuggestionType.Search && s.DisplayText == "dup");
        Assert.Contains(result.Suggestions, s =>
            s.Type == SuggestionType.History && s.DestinationUrl == sharedUrl);
        Assert.Contains(result.Suggestions, s =>
            s.Type == SuggestionType.Search && s.DisplayText == "other");
    }

    [Fact]
    public async Task QueryWithRemote_RemoteThrows_FallsBackToLocalSilently()
    {
        var sut = CreateService(new FakeSearchSuggestionService(throwOnCall: true));
        _historyService.RecordVisit("https://example.com/", "Example", PageTransition.Link);

        var result = await sut.QueryWithRemoteAsync("exa");

        Assert.Equal("exa", result.Query);
        Assert.NotEmpty(result.Suggestions);
        Assert.DoesNotContain(result.Suggestions, s => s.Type == SuggestionType.Search);
    }

    [Fact]
    public async Task QueryWithRemote_RemoteTimesOut_FallsBackToLocal()
    {
        var sut = CreateService(
            new FakeSearchSuggestionService(delay: TimeSpan.FromSeconds(2)),
            timeout: TimeSpan.FromMilliseconds(100));
        _historyService.RecordVisit("https://example.com/", "Example", PageTransition.Link);

        var result = await sut.QueryWithRemoteAsync("exa");

        Assert.NotEmpty(result.Suggestions);
        Assert.DoesNotContain(result.Suggestions, s => s.Type == SuggestionType.Search);
    }

    [Fact]
    public async Task QueryWithRemote_CancelledToken_ReturnsLocalWithoutThrowing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var sut = CreateService(new FakeSearchSuggestionService(delay: TimeSpan.FromMilliseconds(50)));

        var result = await sut.QueryWithRemoteAsync("exa", cts.Token);

        Assert.Equal("exa", result.Query);
        Assert.DoesNotContain(result.Suggestions, s => s.Type == SuggestionType.Search);
    }

    [Fact]
    public async Task QueryWithRemote_EchoesQueryForStaleResponseGuard()
    {
        var sut = CreateService(new FakeSearchSuggestionService(["x"]));

        var result = await sut.QueryWithRemoteAsync("  old-query  ");

        // 回显的是 trim 后的 Query，UI 据此与当前输入比对，丢弃过期响应。
        Assert.Equal("old-query", result.Query);
    }

    [Fact]
    public async Task QueryWithRemote_EmptyInput_DoesNotCallRemote()
    {
        var fake = new FakeSearchSuggestionService(["x"]);
        var sut = CreateService(fake);

        await sut.QueryWithRemoteAsync("   ");

        Assert.Equal(0, fake.CallCount);
    }

    [Fact]
    public void QueryLocal_ReturnsSynchronousResult()
    {
        var sut = CreateService(new FakeSearchSuggestionService(["x"]));
        _historyService.RecordVisit("https://example.com/", "Example", PageTransition.Link);

        var result = sut.QueryLocal("exa");

        Assert.Equal("exa", result.Query);
        Assert.NotEmpty(result.Suggestions);
    }

    [Fact]
    public void CommitSelection_NewShortcut_IsInsertedWithHitsOne()
    {
        var sut = CreateService();

        sut.CommitSelection(LocalSuggestion("https://example.com/"), rawInput: "exa");

        var shortcut = _shortcutRepo.Find("exa");
        Assert.NotNull(shortcut);
        Assert.Equal(1, shortcut!.NumberOfHits);
        Assert.Equal(Now, shortcut.LastAccessTime);
        // 同时给历史记一次 typed 访问。
        Assert.Equal(1, _historyRepo.Find("https://example.com/")!.TypedCount);
    }

    [Fact]
    public void CommitSelection_RepeatedShortcut_IncrementsHits()
    {
        var sut = CreateService();
        var suggestion = LocalSuggestion("https://example.com/");

        sut.CommitSelection(suggestion, rawInput: "exa");
        sut.CommitSelection(suggestion, rawInput: "exa");

        Assert.Equal(2, _shortcutRepo.Find("exa")!.NumberOfHits);
    }

    [Fact]
    public void CommitSelection_SearchSuggestion_DoesNotWriteHistory()
    {
        var sut = CreateService();
        var search = new OmniboxSuggestion
        {
            Type = SuggestionType.Search,
            Match = MatchMode.Prefix,
            DisplayText = "news today",
            Description = "Bing",
            DestinationUrl = SearchEngine.Bing.BuildUrl("news today"),
            FillIntoEdit = "news today",
            Score = 30,
            CanDelete = false,
            IsBookmarked = false,
        };

        sut.CommitSelection(search, rawInput: "news");

        Assert.Empty(_historyRepo.GetAll());
        // 搜索联想也不产生捷径。
        Assert.Empty(_shortcutRepo.GetAll());
    }

    [Fact]
    public void CommitRawText_RecordsTypedHistoryVisit()
    {
        var sut = CreateService();

        sut.CommitRawText("example.com", "http://example.com/", "Example");

        var entry = _historyRepo.Find("http://example.com/");
        Assert.NotNull(entry);
        Assert.Equal(1, entry!.VisitCount);
        Assert.Equal(1, entry.TypedCount);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private sealed class FakeSearchSuggestionService : ISearchSuggestionService
    {
        private readonly IReadOnlyList<string> _terms;
        private readonly TimeSpan _delay;
        private readonly bool _throwOnCall;

        public int CallCount { get; private set; }

        public FakeSearchSuggestionService(
            IReadOnlyList<string>? terms = null,
            TimeSpan? delay = null,
            bool throwOnCall = false)
        {
            _terms = terms ?? Array.Empty<string>();
            _delay = delay ?? TimeSpan.Zero;
            _throwOnCall = throwOnCall;
        }

        public async Task<IReadOnlyList<string>> GetSuggestionsAsync(string query, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_delay > TimeSpan.Zero)
            {
                await Task.Delay(_delay, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (_throwOnCall)
            {
                throw new InvalidOperationException("simulated remote failure");
            }

            return _terms;
        }
    }
}
