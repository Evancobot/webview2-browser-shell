using ChromeClone.Core.Navigation;

namespace ChromeClone.Core.History;

/// <summary>
/// 应用层访问历史的唯一入口：把一次导航归一化后 Upsert 进仓储，
/// 维护 visit_count / typed_count / last_visit_time，并按 transition 决定是否计数。
/// App 只依赖本服务，不直接操作仓储。
/// </summary>
public sealed class HistoryService
{
    private static readonly HashSet<string> RecordableSchemes =
        new(StringComparer.OrdinalIgnoreCase) { Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeFile };

    private readonly IHistoryRepository _repository;
    private readonly Func<DateTimeOffset> _clock;

    public HistoryService(IHistoryRepository repository, Func<DateTimeOffset>? clock = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// 记录一次成功导航。Reload / 前进后退不增加访问计数（防刷新灌水）；
    /// 非 http/https/file 的 scheme（如 newtab 虚拟主机）忽略。
    /// </summary>
    public HistoryEntry? RecordVisit(string? url, string? title, PageTransition transition)
    {
        var key = UrlNormalizer.Normalize(url);
        if (key.Length == 0 || !IsRecordable(key))
        {
            return null;
        }

        var core = transition.CoreType();
        if (core == PageTransition.Reload || transition.HasQualifier(PageTransition.ForwardBack))
        {
            // 刷新/前进后退：若已存在仅刷新标题与最近访问时间，不计 VisitCount。
            if (_repository.Find(key) is { } existing)
            {
                existing.Title = string.IsNullOrWhiteSpace(title) ? existing.Title : title!;
                existing.LastVisitTime = _clock();
                _repository.Upsert(existing);
                return existing;
            }

            // 首次见到的 URL 即便来自 reload 也仍落一条，计数为 1。
        }

        var now = _clock();
        var isTyped = core == PageTransition.Typed || transition.HasQualifier(PageTransition.FromAddressBar);

        if (_repository.Find(key) is { } found)
        {
            found.VisitCount += 1;
            if (isTyped)
            {
                found.TypedCount += 1;
            }
            if (!string.IsNullOrWhiteSpace(title))
            {
                found.Title = title!;
            }
            found.LastVisitTime = now;
            found.Hidden = false;
            _repository.Upsert(found);
            return found;
        }

        var entry = new HistoryEntry
        {
            Url = key,
            Title = title?.Trim() ?? string.Empty,
            VisitCount = 1,
            TypedCount = isTyped ? 1 : 0,
            LastVisitTime = now,
            CreatedTime = now,
            Hidden = false,
        };
        _repository.Upsert(entry);
        return entry;
    }

    /// <summary>删除一条历史（Omnibox 的 Delete 键）。</summary>
    public bool Delete(string? url) => _repository.Delete(UrlNormalizer.Normalize(url));

    public IReadOnlyList<HistoryEntry> GetAll() => _repository.GetAll();

    public void Flush() => _repository.Flush();

    private static bool IsRecordable(string normalizedUrl)
    {
        if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        // 新标签页虚拟主机（chromeclone://newtab 之类）不进历史。
        if (uri.Host.EndsWith("newtab", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return RecordableSchemes.Contains(uri.Scheme);
    }
}
