using System.IO;
using ChromeClone.Core.Bookmarks;
using ChromeClone.Core.History;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Omnibox;
using ChromeClone.Core.Preferences;
using ChromeClone.Core.Search;
using ChromeClone.Core.Shortcuts;
using ChromeClone.Data.Bookmarks;
using ChromeClone.Data.History;
using ChromeClone.Data.Import;
using ChromeClone.Data.Shortcuts;
using ChromeClone.Engine;
using Microsoft.Data.Sqlite;

namespace ChromeClone.App.Services;

/// <summary>
/// 应用组合根：集中构造历史/书签/捷径三个 SQLite 仓储、核心服务与 Omnibox 编排。
/// UI 只拿这里暴露的服务，不直接持有 SqliteConnection。仓储以 Core 接口类型暴露，
/// 替换实现不影响 Engine/Service；历史埋点只在本类订阅
/// <see cref="IBrowserView.StateChanged"/>，Engine 不写任何存储。
/// M3 起数据落在 Profile 的 data/chromeclone.db（WAL）；首次空库可选后台导入 Edge/Chrome。
/// </summary>
public sealed class ProfileServices : IDisposable
{
    private readonly Dictionary<IBrowserView, EventHandler<NavigationSnapshot>> _historyHandlers = new();
    private string? _lastRecordedUrl;

    public ProfileServices()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChromeClone",
            "User Data");
        var dataDir = Path.Combine(root, "data");
        Directory.CreateDirectory(dataDir);

        var dbPath = Path.Combine(dataDir, "chromeclone.db");
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();

        HistoryRepository = new SqliteHistoryRepository(ConnectionString);
        BookmarkRepository = new SqliteBookmarkRepository(ConnectionString);
        ShortcutRepository = new SqliteShortcutRepository(ConnectionString);

        // 首次运行（书签表为空）写入编程种子；Core 不偷偷落盘，由 App 决定。
        if (BookmarkRepository.GetAll().Count == 0)
        {
            foreach (var bookmark in BookmarkSeeder.CreateDefaults())
            {
                BookmarkRepository.Upsert(bookmark);
            }
        }

        // M4 偏好：用户层 Preferences（与数据目录同根的用户数据根），策略取注册表，命令行取启动参数。
        UserDataRoot = root;
        var preferencesPath = Path.Combine(root, "Preferences");
        PreferenceStore = new JsonPreferenceStore(preferencesPath);
        PolicySource = new RegistryPolicySource();
        CommandLineSource = new CommandLineSource();
        Preferences = new PreferenceService(PolicySource, CommandLineSource, PreferenceStore);
        ThemeManager = new ThemeManager(Preferences);
        ThemeManager.ApplyInitial();

        History = new HistoryService(HistoryRepository);
        Classifier = new InputClassifier(SearchEngine.Bing, KeywordRegistry.CreateDefault());
        Engine = new OmniboxEngine(HistoryRepository, BookmarkRepository, ShortcutRepository);
        Omnibox = new OmniboxService(
            Engine,
            ShortcutRepository,
            History,
            SearchEngine.Bing,
            remote: new BingSearchSuggestionService());

        // 订阅偏好变更，统一将 Tier-1 开关即时应用到 Core 服务（无需重启）。
        Preferences.Changed += OnPreferencesChanged;
        ApplyPreferenceState();
    }

    /// <summary>我方 SQLite 库连接串（导入器复用同一库）。</summary>
    public string ConnectionString { get; }

    /// <summary>用户数据根目录（Preferences 与 data/ 所在目录）。</summary>
    public string UserDataRoot { get; }

    public IHistoryRepository HistoryRepository { get; }

    public IBookmarkRepository BookmarkRepository { get; }

    public IShortcutRepository ShortcutRepository { get; }

    public HistoryService History { get; }

    public InputClassifier Classifier { get; }

    public OmniboxEngine Engine { get; }

    public OmniboxService Omnibox { get; }

    /// <summary>四层偏好合并服务（UI 只经此访问设置，不直接读文件/注册表）。</summary>
    public PreferenceService Preferences { get; }

    public JsonPreferenceStore PreferenceStore { get; }

    public RegistryPolicySource PolicySource { get; }

    public CommandLineSource CommandLineSource { get; }

    public ThemeManager ThemeManager { get; }

    /// <summary>
    /// 响应 Preferences.Changed（批量重置也会触发 Key=null 的一次性事件）。
    /// 对 Classifier 和 Omnibox 全部重算——Tier-1 开关必须即时生效，不管改的是哪一个键。
    /// </summary>
    private void OnPreferencesChanged(object? sender, PreferenceChangedEventArgs e)
    {
        ApplyPreferenceState();
    }

    private void ApplyPreferenceState()
    {
        var engineId = Preferences.Get<string>(PreferenceNames.DefaultSearchEngine);
        var engine = SearchEngine.FromId(engineId);
        Classifier.UpdateDefaultEngine(engine);
        Omnibox.UpdateSearchEngine(engine);

        var shortcutOn = Preferences.Get<bool>(PreferenceNames.SearchShowShortcuts);
        var historyOn = Preferences.Get<bool>(PreferenceNames.SearchShowHistory);
        var bookmarkOn = Preferences.Get<bool>(PreferenceNames.SearchShowBookmarks);
        var remoteOn = Preferences.Get<bool>(PreferenceNames.SearchSuggestEnabled);

        var newOptions = OmniboxOptions.Default with
        {
            EnableShortcutSuggestions = shortcutOn,
            EnableHistorySuggestions = historyOn,
            EnableBookmarkSuggestions = bookmarkOn,
            EnableSearchSuggestions = remoteOn,
        };

        var newEngine = new OmniboxEngine(
            HistoryRepository,
            BookmarkRepository,
            ShortcutRepository,
            options: newOptions);
        Omnibox.UpdateEngine(newEngine);
    }

    /// <summary>
    /// 生效的下载目录：偏好显式配置时用偏好值，否则回退系统“下载”文件夹（M5 下载功能消费）。
    /// </summary>
    public string EffectiveDownloadDirectory
    {
        get
        {
            var configured = Preferences.Get<string>(PreferenceNames.DownloadDirectory);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured;
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
        }
    }

    /// <summary>
    /// 一次性引导：检测到 Edge/Chrome 数据且本地历史库为空时，后台异步导入，不阻塞启动、不弹模态。
    /// 任何异常都吞掉（仅返回 false），保证导入失败不影响浏览器与已有数据（DoD#3）。
    /// </summary>
    public Task<bool> TryImportChromiumDataInBackgroundAsync(IProgress<ImportProgress>? progress = null)
    {
        if (HistoryRepository.GetAll().Count > 0)
        {
            return Task.FromResult(false);
        }

        var profile = ChromiumProfileLocator.LocateAvailable().FirstOrDefault();
        if (profile is null || !File.Exists(profile.HistoryPath))
        {
            return Task.FromResult(false);
        }

        var selectedProfile = profile;
        return Task.Run(async () =>
        {
            try
            {
                var importer = new ChromiumImporter(ConnectionString);
                await importer.ImportAsync(selectedProfile, progress).ConfigureAwait(false);
                return true;
            }
            catch (Exception)
            {
                // 引导导入是尽力而为：失败不影响应用启动与已有数据。
                return false;
            }
        });
    }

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
    }

    /// <summary>SQLite 仓储即时落盘，无内存脏数据需要刷盘；释放持有注册表句柄的策略源。</summary>
    public void Dispose()
    {
        Preferences.Changed -= OnPreferencesChanged;
        PolicySource.Dispose();
    }
}
