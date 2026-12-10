using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Shortcuts;

namespace ChromeClone.Core.Omnibox;

/// <summary>
/// 纯同步、零 IO 零网络的本地建议引擎：O(n) 扫描三类仓储 → 字段匹配打分
/// → 确定性稳定排序 → 跨组按归一化 URL 去重 → 分组限流/总限流。
/// 打分权重全部来自 <see cref="OmniboxOptions"/>，禁止拿 PageTransition 枚举值当权重。
/// </summary>
public sealed class OmniboxEngine
{
    private readonly IHistoryRepository _history;
    private readonly IBookmarkRepository _bookmarks;
    private readonly IShortcutRepository _shortcuts;
    private readonly OmniboxOptions _options;
    private readonly Func<DateTimeOffset> _clock;

    public OmniboxEngine(
        IHistoryRepository history,
        IBookmarkRepository bookmarks,
        IShortcutRepository shortcuts,
        OmniboxOptions? options = null,
        Func<DateTimeOffset>? clock = null)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _bookmarks = bookmarks ?? throw new ArgumentNullException(nameof(bookmarks));
        _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
        _options = options ?? OmniboxOptions.Default;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// 根据当前输入返回建议。空/空白输入返回按热度排序的 Top 站点（不做字段匹配）。
    /// </summary>
    public IReadOnlyList<OmniboxSuggestion> Query(string? input)
    {
        var now = _clock();

        if (string.IsNullOrWhiteSpace(input))
        {
            return BuildTopSites(now);
        }

        var query = input.Trim();
        var candidates = new List<ScoredCandidate>(32);

        if (_options.EnableShortcutSuggestions)
        {
            foreach (var entry in _shortcuts.GetAll())
            {
                var scored = ScoreShortcut(entry, query, now);
                if (scored is not null)
                {
                    candidates.Add(scored);
                }
            }
        }

        if (_options.EnableHistorySuggestions)
        {
            foreach (var entry in _history.GetAll())
            {
                if (entry.Hidden)
                {
                    continue;
                }

                var scored = ScoreHistory(entry, query, now);
                if (scored is not null)
                {
                    candidates.Add(scored);
                }
            }
        }

        if (_options.EnableBookmarkSuggestions)
        {
            foreach (var entry in _bookmarks.GetAll())
            {
                var scored = ScoreBookmark(entry, query, now);
                if (scored is not null)
                {
                    candidates.Add(scored);
                }
            }
        }

        // 全局确定性排序后再分组截断，保证每组保留的都是组内最强项。
        candidates.Sort(CompareCandidates);

        var kept = new List<ScoredCandidate>(candidates.Count);
        var perGroup = new Dictionary<SuggestionType, int>
        {
            [SuggestionType.Shortcut] = 0,
            [SuggestionType.History] = 0,
            [SuggestionType.Bookmark] = 0,
        };

        foreach (var candidate in candidates)
        {
            var limit = candidate.Suggestion.Type switch
            {
                SuggestionType.Shortcut => _options.MaxShortcuts,
                SuggestionType.History => _options.MaxHistory,
                SuggestionType.Bookmark => _options.MaxBookmarks,
                _ => _options.MaxSearch,
            };

            if (perGroup[candidate.Suggestion.Type] >= limit)
            {
                continue;
            }

            perGroup[candidate.Suggestion.Type]++;
            kept.Add(candidate);

            if (kept.Count >= _options.MaxTotal)
            {
                break;
            }
        }

        // 跨组按归一化 URL 去重：同 URL 只保留排序最靠前（最强）的一条，
        // 但把书签标记合并到保留项上。
        return DeduplicateByDestination(kept);
    }

    private IReadOnlyList<OmniboxSuggestion> BuildTopSites(DateTimeOffset now)
    {
        // 空输入 Top 站点依赖历史，若历史建议被禁用则直接返回空列表。
        if (!_options.EnableHistorySuggestions)
        {
            return Array.Empty<OmniboxSuggestion>();
        }

        var bookmarked = BuildBookmarkUrlSet();
        var candidates = new List<ScoredCandidate>();

        foreach (var entry in _history.GetAll())
        {
            if (entry.Hidden)
            {
                continue;
            }

            var suggestion = new OmniboxSuggestion
            {
                Type = SuggestionType.History,
                Match = MatchMode.None,
                DisplayText = string.IsNullOrEmpty(entry.Title) ? entry.Url : entry.Title,
                Description = entry.Url,
                DestinationUrl = entry.Url,
                FillIntoEdit = entry.Url,
                Score = 0,
                CanDelete = true,
                IsBookmarked = bookmarked.Contains(entry.Url),
            };

            candidates.Add(new ScoredCandidate(
                suggestion,
                entry.LastVisitTime,
                entry.VisitCount,
                SortText: entry.Url));
        }

        // Top 站点：访问次数优先，其次最近访问、URL 字典序，结果确定可断言。
        candidates.Sort((a, b) =>
        {
            var byCount = b.Count.CompareTo(a.Count);
            if (byCount != 0)
            {
                return byCount;
            }

            var byTime = b.LastAccess.CompareTo(a.LastAccess);
            if (byTime != 0)
            {
                return byTime;
            }

            return string.CompareOrdinal(a.SortText, b.SortText);
        });

        return candidates
            .Take(_options.EmptyInputTopSites)
            .Select(c => c.Suggestion)
            .ToArray();
    }

    private ScoredCandidate? ScoreHistory(HistoryEntry entry, string query, DateTimeOffset now)
    {
        var host = UrlNormalizer.TryGetHost(entry.Url);
        var match = BestFieldMatch(
            query,
            host,
            entry.Url,
            entry.Title,
            _options.HostPrefixScore,
            _options.HostContainsScore,
            _options.UrlPrefixScore,
            _options.UrlContainsScore,
            _options.TitlePrefixScore,
            _options.TitleContainsScore);

        if (match is null)
        {
            return null;
        }

        var frequency =
            (_options.HistoryVisitWeight * Math.Log2(1 + entry.VisitCount))
            + (_options.HistoryTypedWeight * Math.Log2(1 + entry.TypedCount));

        var score = match.Value.Score
            + frequency
            + Freshness(entry.LastVisitTime, now)
            + _options.HistoryBaseScore
            + ExactBonus(query, host, entry.Url);

        var suggestion = new OmniboxSuggestion
        {
            Type = SuggestionType.History,
            Match = match.Value.Mode,
            DisplayText = string.IsNullOrEmpty(entry.Title) ? entry.Url : entry.Title,
            Description = entry.Url,
            DestinationUrl = entry.Url,
            FillIntoEdit = entry.Url,
            Score = score,
            CanDelete = true,
            IsBookmarked = _bookmarks.Exists(entry.Url),
        };

        return new ScoredCandidate(suggestion, entry.LastVisitTime, entry.VisitCount, entry.Url);
    }

    private ScoredCandidate? ScoreShortcut(ShortcutEntry entry, string query, DateTimeOffset now)
    {
        // Text（用户原始输入）按 host 级权重处理，URL/Contents 走普通字段权重。
        var match = BestFieldMatch(
            query,
            entry.Text,
            entry.Url,
            entry.Contents,
            _options.HostPrefixScore,
            _options.HostContainsScore,
            _options.UrlPrefixScore,
            _options.UrlContainsScore,
            _options.TitlePrefixScore,
            _options.TitleContainsScore);

        if (match is null)
        {
            return null;
        }

        var frequency = _options.ShortcutHitsWeight * Math.Log2(1 + entry.NumberOfHits);
        var score = match.Value.Score
            + frequency
            + Freshness(entry.LastAccessTime, now)
            + _options.ShortcutBaseScore
            + ExactBonus(query, UrlNormalizer.TryGetHost(entry.Url), entry.Url);

        var display = string.IsNullOrEmpty(entry.Contents) ? entry.Url : entry.Contents;
        var suggestion = new OmniboxSuggestion
        {
            Type = SuggestionType.Shortcut,
            Match = match.Value.Mode,
            DisplayText = display,
            Description = string.IsNullOrEmpty(entry.Description) ? entry.Url : entry.Description,
            DestinationUrl = entry.Url,
            FillIntoEdit = string.IsNullOrEmpty(entry.FillIntoEdit) ? entry.Url : entry.FillIntoEdit,
            Score = score,
            Keyword = entry.Keyword,
            CanDelete = true,
            IsBookmarked = _bookmarks.Exists(entry.Url),
        };

        return new ScoredCandidate(suggestion, entry.LastAccessTime, entry.NumberOfHits, entry.Url);
    }

    private ScoredCandidate? ScoreBookmark(BookmarkEntry entry, string query, DateTimeOffset now)
    {
        var host = UrlNormalizer.TryGetHost(entry.Url);
        var match = BestFieldMatch(
            query,
            host,
            entry.Url,
            entry.Title,
            _options.HostPrefixScore,
            _options.HostContainsScore,
            _options.UrlPrefixScore,
            _options.UrlContainsScore,
            _options.TitlePrefixScore,
            _options.TitleContainsScore);

        if (match is null)
        {
            return null;
        }

        var score = match.Value.Score
            + Freshness(entry.CreatedTime, now)
            + _options.BookmarkBaseScore
            + ExactBonus(query, host, entry.Url);

        var suggestion = new OmniboxSuggestion
        {
            Type = SuggestionType.Bookmark,
            Match = match.Value.Mode,
            DisplayText = string.IsNullOrEmpty(entry.Title) ? entry.Url : entry.Title,
            Description = entry.Url,
            DestinationUrl = entry.Url,
            FillIntoEdit = entry.Url,
            Score = score,
            CanDelete = false,
            IsBookmarked = true,
        };

        // 书签没有访问计数，排序键的计数固定为 0。
        return new ScoredCandidate(suggestion, entry.CreatedTime, 0, entry.Url);
    }

    /// <summary>
    /// 在 host/url/title 三个字段中取最强的一项匹配（不叠加）。
    /// 每个字段各自比较前缀与包含，返回最高分及对应的匹配模式。
    /// </summary>
    private static FieldMatch? BestFieldMatch(
        string query,
        string host,
        string url,
        string title,
        double hostPrefix,
        double hostContains,
        double urlPrefix,
        double urlContains,
        double titlePrefix,
        double titleContains)
    {
        FieldMatch? best = null;

        Consider(host, hostPrefix, hostContains);
        Consider(url, urlPrefix, urlContains);
        Consider(title, titlePrefix, titleContains);

        return best;

        void Consider(string field, double prefixScore, double containsScore)
        {
            if (string.IsNullOrEmpty(field))
            {
                return;
            }

            if (field.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                if (best is null || prefixScore > best.Value.Score)
                {
                    best = new FieldMatch(prefixScore, MatchMode.Prefix);
                }
            }
            else if (field.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                if (best is null || containsScore > best.Value.Score)
                {
                    best = new FieldMatch(containsScore, MatchMode.Contains);
                }
            }
        }
    }

    private double ExactBonus(string query, string host, string url)
    {
        // 输入恰等于 host 或完整 URL 时给予精确命中加成（大小写不敏感）。
        if (query.Equals(host, StringComparison.OrdinalIgnoreCase)
            || query.Equals(url, StringComparison.OrdinalIgnoreCase))
        {
            return _options.ExactMatchBonus;
        }

        return 0;
    }

    private double Freshness(DateTimeOffset reference, DateTimeOffset now)
    {
        var ageDays = Math.Max(0, (now - reference).TotalDays);
        return _options.FreshnessScale * Math.Exp(-ageDays / _options.FreshnessHalfLifeDays);
    }

    /// <summary>
    /// 确定性 tie-break：Score↓ → LastAccessTime↓ → 计数↓ → DisplayText Ordinal↑。
    /// </summary>
    private static int CompareCandidates(ScoredCandidate a, ScoredCandidate b)
    {
        var byScore = b.Suggestion.Score.CompareTo(a.Suggestion.Score);
        if (byScore != 0)
        {
            return byScore;
        }

        var byTime = b.LastAccess.CompareTo(a.LastAccess);
        if (byTime != 0)
        {
            return byTime;
        }

        var byCount = b.Count.CompareTo(a.Count);
        if (byCount != 0)
        {
            return byCount;
        }

        return string.CompareOrdinal(a.Suggestion.DisplayText, b.Suggestion.DisplayText);
    }

    private HashSet<string> BuildBookmarkUrlSet()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bookmark in _bookmarks.GetAll())
        {
            set.Add(bookmark.Url);
        }

        return set;
    }

    private static IReadOnlyList<OmniboxSuggestion> DeduplicateByDestination(List<ScoredCandidate> ordered)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<OmniboxSuggestion>(ordered.Count);

        foreach (var candidate in ordered)
        {
            var key = UrlNormalizer.Normalize(candidate.Suggestion.DestinationUrl);
            if (!seen.Add(key))
            {
                continue;
            }

            result.Add(candidate.Suggestion);
        }

        return result;
    }

    private readonly record struct FieldMatch(double Score, MatchMode Mode);

    private sealed record ScoredCandidate(
        OmniboxSuggestion Suggestion,
        DateTimeOffset LastAccess,
        int Count,
        string SortText);
}
