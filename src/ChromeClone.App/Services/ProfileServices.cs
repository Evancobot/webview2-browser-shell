using System.IO;
using System.Windows.Threading;
using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Omnibox;
using ChromeClone.Core.Search;
using ChromeClone.Core.Shortcuts;
using ChromeClone.Engine;

namespace ChromeClone.App.Services;

/// <summary>
/// 应用组合根：集中构造历史/书签/捷径三个 JSON 仓储、核心服务与 Omnibox 编排，
/// 并负责防抖落盘与窗口关闭时的同步 Flush。UI 只拿这里暴露的服务，不直接 new 仓储。
/// 历史埋点只在本类订阅 <see cref="IBrowserView.StateChanged"/>，Engine 不写任何存储。
/// </summary>
public sealed class ProfileServices : IDisposable
{
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(700);

    private readonly DispatcherTimer _flushTimer;
    private readonly Dictionary<IBrowserView, EventHandler<NavigationSnapshot>> _historyHandlers = new();
    private string? _lastRecordedUrl;
    private bool _disposed;

    public ProfileServices()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChromeClone",
            "User Data");
        var historyDir = Path.Combine(root, "History");
        var bookmarkDir = Path.Combine(root, "Bookmarks");
        var shortcutDir = Path.Combine(root, "Shortcuts");
        Directory.CreateDirectory(historyDir);
        Directory.CreateDirectory(bookmarkDir);
        Directory.CreateDirectory(shortcutDir);

        var historyPath = Path.Combine(historyDir, "history.json");
        var bookmarkPath = Path.Combine(bookmarkDir, "bookmarks.json");
        var shortcutPath = Path.Combine(shortcutDir, "shortcuts.json");

        HistoryRepository = new JsonHistoryRepository(historyPath);
        BookmarkRepository = new JsonBookmarkRepository(bookmarkPath);
        ShortcutRepository = new JsonShortcutRepository(shortcutPath);

        // 首次运行（书签文件不存在）写入编程种子；Core 不偷偷落盘，由 App 决定。
        if (!File.Exists(bookmarkPath))
        {
            foreach (var bookmark in BookmarkSeeder.CreateDefaults())
            {
                BookmarkRepository.Upsert(bookmark);
            }

            BookmarkRepository.Flush();
        }

        History = new HistoryService(HistoryRepository);
        Classifier = new InputClassifier(SearchEngine.Bing, KeywordRegistry.CreateDefault());
        Engine = new OmniboxEngine(HistoryRepository, BookmarkRepository, ShortcutRepository);
        Omnibox = new OmniboxService(
            Engine,
            ShortcutRepository,
            History,
            SearchEngine.Bing,
            remote: new BingSearchSuggestionService());

        // 防抖落盘：脏数据最多滞后 700ms 写盘，避免每次按键/导航都同步 IO。
        _flushTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FlushInterval };
        _flushTimer.Tick += OnFlushTick;
        _flushTimer.Start();
    }

    public JsonHistoryRepository HistoryRepository { get; }

    public JsonBookmarkRepository BookmarkRepository { get; }

    public JsonShortcutRepository ShortcutRepository { get; }

    public HistoryService History { get; }

    public InputClassifier Classifier { get; }

    public OmniboxEngine Engine { get; }

    public OmniboxService Omnibox { get; }

    /// <summary>
    /// 订阅一个标签视图的状态事件做历史埋点。只在导航完成（!IsLoading）且成功、
    /// URL 相对上一条发生变化时记录一次，加载中的中间事件与失败导航不写历史。
    /// </summary>
    public void AttachHistoryTracking(IBrowserView view)
    {
        if (_historyHandlers.ContainsKey(view))
        {
            return;
        }

        EventHandler<NavigationSnapshot> handler = (_, snapshot) => OnViewStateChanged(snapshot);
        _historyHandlers[view] = handler;
        view.StateChanged += handler;
    }

    public void DetachHistoryTracking(IBrowserView view)
    {
        if (_historyHandlers.Remove(view, out var handler))
        {
            view.StateChanged -= handler;
        }
    }

    private void OnViewStateChanged(NavigationSnapshot snapshot)
    {
        if (snapshot.IsLoading || !snapshot.IsSuccess)
        {
            return;
        }

        var url = snapshot.Url;
        if (string.IsNullOrWhiteSpace(url) || url == _lastRecordedUrl)
        {
            return;
        }

        // 来自普通浏览（链接/重定向等）的访问，非地址栏键入；typed 计数不增加。
        History.RecordVisit(url, snapshot.Title, PageTransition.Link);
        _lastRecordedUrl = url;
        ScheduleFlush();
    }

    private void ScheduleFlush()
    {
        // 重新计时（防抖）：持续变化时不断推迟，直到停顿满一个 Interval 才落盘。
        _flushTimer.Stop();
        _flushTimer.Start();
    }

    private void OnFlushTick(object? sender, EventArgs e)
    {
        FlushIfDirty();
    }

    private void FlushIfDirty()
    {
        if (HistoryRepository.IsDirty)
        {
            HistoryRepository.Flush();
        }

        if (BookmarkRepository.IsDirty)
        {
            BookmarkRepository.Flush();
        }

        if (ShortcutRepository.IsDirty)
        {
            ShortcutRepository.Flush();
        }
    }

    /// <summary>窗口关闭时同步落盘，保证防抖窗口内未写的数据不丢。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _flushTimer.Stop();
        _flushTimer.Tick -= OnFlushTick;
        FlushIfDirty();
    }
}
