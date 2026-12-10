using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using ChromeClone.Core.Shortcuts;

namespace ChromeClone.Core.Omnibox;

/// <summary>
/// Omnibox 编排者：本地建议（<see cref="OmniboxEngine"/>，同步零 IO）+ 在线联想
/// （<see cref="ISearchSuggestionService"/>，异步、1500ms 超时、失败静默降级）。
/// 同时负责提交建议时回写捷径 hits 与历史 typed 计数（Chromium 的学习闭环）。
/// </summary>
public sealed class OmniboxService
{
    private OmniboxEngine _engine;
    private readonly ISearchSuggestionService? _remote;
    private readonly IShortcutRepository _shortcuts;
    private readonly HistoryService _historyService;
    private SearchEngine _searchEngine;
    private readonly OmniboxOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan _remoteTimeout;

    public OmniboxService(
        OmniboxEngine engine,
        IShortcutRepository shortcuts,
        HistoryService historyService,
        SearchEngine searchEngine,
        ISearchSuggestionService? remote = null,
        OmniboxOptions? options = null,
        Func<DateTimeOffset>? clock = null,
        TimeSpan? remoteTimeout = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
        _historyService = historyService ?? throw new ArgumentNullException(nameof(historyService));
        _searchEngine = searchEngine ?? throw new ArgumentNullException(nameof(searchEngine));
        _remote = remote;
        _options = options ?? OmniboxOptions.Default;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _remoteTimeout = remoteTimeout ?? TimeSpan.FromMilliseconds(1500);
    }

    /// <summary>运行时替换默认搜索引擎（偏好变更时调用）。</summary>
    public void UpdateSearchEngine(SearchEngine engine)
    {
        _searchEngine = engine ?? throw new ArgumentNullException(nameof(engine));
    }

    /// <summary>运行时替换本地建议引擎（偏好变更时构造新 OmniboxOptions 后整体替换）。</summary>
    public void UpdateEngine(OmniboxEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
    }

    /// <summary>仅本地建议，同步返回（UI 每次按键先用它即时渲染）。</summary>
    public OmniboxResult QueryLocal(string? query)
    {
        var trimmed = query?.Trim() ?? string.Empty;
        return new OmniboxResult(trimmed, _engine.Query(trimmed));
    }

    /// <summary>
    /// 本地 + 远程合并。先拿到本地结果（已在 <see cref="QueryLocal"/> 渲染过），
    /// 再用链接 CTS 加 1500ms 超时取远程；取消/超时/任何异常都静默回退为纯本地结果。
    /// 返回结果携带 Query，调用方应用前须核对仍等于当前输入。
    /// </summary>
    public async Task<OmniboxResult> QueryWithRemoteAsync(string? query, CancellationToken cancellationToken = default)
    {
        var trimmed = query?.Trim() ?? string.Empty;
        var local = _engine.Query(trimmed);

        if (_remote is null || trimmed.Length == 0 || !_options.EnableSearchSuggestions)
        {
            return new OmniboxResult(trimmed, local);
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(_remoteTimeout);

        IReadOnlyList<string> remoteTerms;
        try
        {
            remoteTerms = await _remote.GetSuggestionsAsync(trimmed, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new OmniboxResult(trimmed, local); // 超时/取消：静默降级
        }
        catch
        {
            return new OmniboxResult(trimmed, local); // 任何网络异常：静默降级
        }

        if (remoteTerms.Count == 0)
        {
            return new OmniboxResult(trimmed, local);
        }

        return new OmniboxResult(trimmed, MergeRemote(trimmed, local, remoteTerms));
    }

    private IReadOnlyList<OmniboxSuggestion> MergeRemote(
        string query,
        IReadOnlyList<OmniboxSuggestion> local,
        IReadOnlyList<string> remoteTerms)
    {
        // 按归一化目标 URL 去重，本地项优先（学习过的历史/捷径强于在线联想）。
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var merged = new List<OmniboxSuggestion>(local.Count + remoteTerms.Count);

        foreach (var suggestion in local)
        {
            seen.Add(UrlNormalizer.Normalize(suggestion.DestinationUrl));
            merged.Add(suggestion);
        }

        var added = 0;
        foreach (var term in remoteTerms)
        {
            if (string.IsNullOrWhiteSpace(term) || added >= _options.MaxSearch)
            {
                continue;
            }

            var destination = _searchEngine.BuildUrl(term);
            if (!seen.Add(UrlNormalizer.Normalize(destination)))
            {
                continue; // 与本地或已加联想同 URL，跳过
            }

            // 服务端顺序越靠前分越高：30 + (MaxSearch - 序号)。
            var score = _options.SearchBaseScore + (_options.MaxSearch - added);
            merged.Add(new OmniboxSuggestion
            {
                Type = SuggestionType.Search,
                Match = MatchMode.Prefix,
                DisplayText = term,
                Description = _searchEngine.DisplayName,
                DestinationUrl = destination,
                FillIntoEdit = term,
                Score = score,
                CanDelete = false,
                IsBookmarked = false,
            });
            added++;
        }

        // 本地项已按引擎分数有序，搜索项追加在后；最后做总数限流。
        return merged.Take(_options.MaxTotal).ToArray();
    }

    /// <summary>
    /// 提交一条建议：回写捷径（命中 hits++，否则插入）并给历史记一次带地址栏来源的访问。
    /// 原文回车（无建议项）走 <see cref="CommitRawText"/>。
    /// </summary>
    public void CommitSelection(OmniboxSuggestion suggestion, string rawInput)
    {
        if (suggestion is null)
        {
            throw new ArgumentNullException(nameof(suggestion));
        }

        var now = _clock();
        var isKeyword = suggestion.Keyword is not null;
        var transition = isKeyword
            ? PageTransition.Keyword | PageTransition.FromAddressBar
            : PageTransition.Typed | PageTransition.FromAddressBar;

        if (suggestion.Type == SuggestionType.History || suggestion.Type == SuggestionType.Shortcut)
        {
            UpsertShortcut(suggestion, rawInput, now, isKeyword);
        }

        // 在线搜索联想本身不是已访问页面，不写历史；其余建议按其目标 URL 记一次 typed 访问。
        if (suggestion.Type != SuggestionType.Search)
        {
            _historyService.RecordVisit(suggestion.DestinationUrl, suggestion.DisplayText, transition);
        }
    }

    /// <summary>原文回车：按地址栏键入记录历史（搜索词/URL 的具体分类由调用方导航时决定）。</summary>
    public void CommitRawText(string rawInput, string destinationUrl, string? title)
    {
        if (string.IsNullOrWhiteSpace(destinationUrl))
        {
            return;
        }

        _historyService.RecordVisit(
            destinationUrl,
            string.IsNullOrWhiteSpace(title) ? rawInput : title,
            PageTransition.Typed | PageTransition.FromAddressBar);
    }

    private void UpsertShortcut(
        OmniboxSuggestion suggestion,
        string rawInput,
        DateTimeOffset now,
        bool isKeyword)
    {
        var text = string.IsNullOrWhiteSpace(rawInput) ? suggestion.FillIntoEdit : rawInput.Trim();
        var existing = _shortcuts.Find(text);

        if (existing is null)
        {
            _shortcuts.Upsert(new ShortcutEntry
            {
                Text = text,
                FillIntoEdit = suggestion.FillIntoEdit,
                Url = UrlNormalizer.Normalize(suggestion.DestinationUrl),
                Contents = suggestion.DisplayText,
                Description = suggestion.Description ?? suggestion.DestinationUrl,
                Transition = isKeyword ? PageTransition.Keyword : PageTransition.Typed,
                Keyword = suggestion.Keyword,
                LastAccessTime = now,
                NumberOfHits = 1,
            });
            return;
        }

        existing.NumberOfHits++;
        existing.LastAccessTime = now;
        existing.FillIntoEdit = suggestion.FillIntoEdit;
        existing.Url = UrlNormalizer.Normalize(suggestion.DestinationUrl);
        existing.Contents = suggestion.DisplayText;
        existing.Description = suggestion.Description ?? suggestion.DestinationUrl;
        _shortcuts.Upsert(existing);
    }
}
