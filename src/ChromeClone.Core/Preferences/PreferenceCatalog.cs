namespace ChromeClone.Core.Preferences;

/// <summary>全部偏好键名常量，点分小写下划线，可直接映射注册表/命令行。</summary>
public static class PreferenceNames
{
    // 外观
    public const string Theme = "app.theme";
    public const string FontSize = "app.font_size";
    public const string ZoomPercent = "app.zoom_percent";
    public const string ShowBookmarksBar = "app.show_bookmarks_bar";
    public const string ShowHomeButton = "app.show_home_button";

    // 启动
    public const string StartupAction = "startup.action";
    public const string StartupUrls = "startup.urls";
    public const string NewTabUseHomepage = "newtab.use_homepage";
    public const string HomepageUrl = "homepage.url";
    public const string NewTabShowShortcuts = "newtab.show_shortcuts";

    // 搜索
    public const string DefaultSearchEngine = "default_search_engine";
    public const string SearchSuggestEnabled = "search.suggest_enabled";
    public const string SearchShowHistory = "search.show_history_matches";
    public const string SearchShowBookmarks = "search.show_bookmark_matches";
    public const string SearchShowShortcuts = "search.show_shortcut_matches";
    public const string SearchAllowRemoteSuggest = "search.allow_search_suggest";

    // 隐私
    public const string DntEnabled = "privacy.send_do_not_track";
    public const string BlockThirdPartyCookies = "privacy.block_third_party_cookies";
    public const string ClearOnExit = "privacy.clear_on_exit";
    public const string TelemetryEnabled = "privacy.telemetry_enabled";
    public const string PrefetchEnabled = "privacy.prefetch_enabled";
    public const string SafeBrowsingEnabled = "privacy.safe_browsing_enabled";
    public const string HyperlinkAuditEnabled = "privacy.hyperlink_audit_enabled";

    // 下载
    public const string DownloadDirectory = "download.default_directory";
    public const string DownloadPromptLocation = "download.prompt_for_location";
    public const string DownloadAutoOpen = "download.auto_open_enabled";

    // 语言
    public const string AppLocale = "language.app_locale";
    public const string SpellcheckEnabled = "language.spellcheck_enabled";
    public const string TranslateEnabled = "language.translate_enabled";

    // 密码
    public const string PasswordSavePrompt = "password.save_prompt_enabled";
    public const string PasswordAutoSignin = "password.auto_signin_enabled";
    public const string PasswordLeakCheck = "password.check_leaked_enabled";

    // 关于（只读，运行期由 App 填充展示，不进持久化）
    public const string AboutAppName = "about.app_name";
    public const string AboutVersion = "about.version";
    public const string AboutChannel = "about.channel";
    public const string AboutEngine = "about.engine";
    public const string AboutRuntime = "about.runtime";
    public const string AboutOs = "about.os";
    public const string AboutProfilePath = "about.profile_path";
    public const string AboutDataPath = "about.data_path";
}

/// <summary>
/// 40 个首版高频键的元数据与默认值唯一来源（总计划 §4.4）。
/// 可写 32（Tier-1 18 + Tier-2 14）+ 只读关于 8。
/// </summary>
public static class PreferenceCatalog
{
    private static readonly HashSet<string> ThemeValues =
        new(StringComparer.OrdinalIgnoreCase) { "system", "light", "dark" };

    private static readonly HashSet<string> FontSizeValues =
        new(StringComparer.OrdinalIgnoreCase) { "small", "medium", "large" };

    private static readonly HashSet<string> StartupActionValues =
        new(StringComparer.OrdinalIgnoreCase) { "continue", "newtab", "url" };

    private static readonly HashSet<string> EngineValues =
        new(StringComparer.OrdinalIgnoreCase) { "bing", "google", "baidu", "duckduckgo" };

    private static readonly PreferenceKey[] Keys =
    {
        // ---- 外观（5）----
        K(PreferenceNames.Theme, typeof(string), "light", PreferencePanel.Appearance, "主题",
            new[] { "主题", "外观", "深色", "暗色", "浅色", "theme", "dark", "light" },
            "选择浅色、深色或跟随系统的界面主题。", tierOne: true, allowed: ThemeValues),
        K(PreferenceNames.FontSize, typeof(string), "medium", PreferencePanel.Appearance, "字体大小",
            new[] { "字体", "字号", "大小", "font", "size" },
            "调整页面字体的默认大小。", allowed: FontSizeValues),
        K(PreferenceNames.ZoomPercent, typeof(int), 100, PreferencePanel.Appearance, "页面缩放",
            new[] { "缩放", "比例", "zoom", "scale" },
            "设置默认页面缩放百分比。"),
        K(PreferenceNames.ShowBookmarksBar, typeof(bool), false, PreferencePanel.Appearance, "显示书签栏",
            new[] { "书签栏", "书签", "bookmark", "bar" },
            "在工具栏下方显示书签栏。"),
        K(PreferenceNames.ShowHomeButton, typeof(bool), true, PreferencePanel.Appearance, "显示主页按钮",
            new[] { "主页", "首页", "按钮", "home" },
            "在地址栏旁显示主页按钮。", tierOne: true),

        // ---- 启动（5）----
        K(PreferenceNames.StartupAction, typeof(string), "newtab", PreferencePanel.Startup, "启动时",
            new[] { "启动", "开机", "startup", "launch" },
            "选择浏览器启动时打开的页面。", tierOne: true, allowed: StartupActionValues),
        K(PreferenceNames.StartupUrls, typeof(string[]), Array.Empty<string>(), PreferencePanel.Startup, "启动网址",
            new[] { "启动", "网址", "url", "startup" },
            "启动时打开的一组网址（启动方式为“打开特定网页”时生效）。", tierOne: true),
        K(PreferenceNames.NewTabUseHomepage, typeof(bool), false, PreferencePanel.Startup, "新标签页使用主页",
            new[] { "新标签", "主页", "newtab", "homepage" },
            "打开新标签页时加载主页而非默认新标签页。", tierOne: true),
        K(PreferenceNames.HomepageUrl, typeof(string), "https://www.bing.com", PreferencePanel.Startup, "主页网址",
            new[] { "主页", "首页", "网址", "homepage", "url" },
            "主页按钮与新标签页跳转的网址。", tierOne: true),
        K(PreferenceNames.NewTabShowShortcuts, typeof(bool), true, PreferencePanel.Startup, "新标签页显示快捷方式",
            new[] { "新标签", "快捷方式", "shortcuts" },
            "在新标签页显示常用网站快捷方式。"),

        // ---- 搜索（6）----
        K(PreferenceNames.DefaultSearchEngine, typeof(string), "bing", PreferencePanel.Search, "默认搜索引擎",
            new[] { "搜索引擎", "默认搜索", "search", "engine" },
            "地址栏输入关键词时使用的默认搜索引擎。", tierOne: true, allowed: EngineValues),
        K(PreferenceNames.SearchSuggestEnabled, typeof(bool), true, PreferencePanel.Search, "启用地址栏建议",
            new[] { "建议", "联想", "下拉", "suggest" },
            "输入时在地址栏显示本地匹配建议。", tierOne: true),
        K(PreferenceNames.SearchShowHistory, typeof(bool), true, PreferencePanel.Search, "显示历史记录匹配",
            new[] { "历史", "记录", "history" },
            "在建议中包含浏览历史匹配。", tierOne: true),
        K(PreferenceNames.SearchShowBookmarks, typeof(bool), true, PreferencePanel.Search, "显示书签匹配",
            new[] { "书签", "bookmark" },
            "在建议中包含书签匹配。", tierOne: true),
        K(PreferenceNames.SearchShowShortcuts, typeof(bool), true, PreferencePanel.Search, "显示快捷方式匹配",
            new[] { "快捷方式", "捷径", "shortcut" },
            "在建议中包含快捷方式匹配。", tierOne: true),
        K(PreferenceNames.SearchAllowRemoteSuggest, typeof(bool), true, PreferencePanel.Search, "允许远程搜索建议",
            new[] { "远程", "联网", "建议", "remote", "suggest" },
            "向搜索引擎请求实时联网建议（后续里程碑启用）。"),

        // ---- 隐私（7）----
        K(PreferenceNames.DntEnabled, typeof(bool), false, PreferencePanel.Privacy, "发送“请勿跟踪”请求",
            new[] { "请勿跟踪", "跟踪", "dnt", "track" },
            "随导航请求发送 Do Not Track 标头（后续里程碑启用）。"),
        K(PreferenceNames.BlockThirdPartyCookies, typeof(bool), false, PreferencePanel.Privacy, "阻止第三方 Cookie",
            new[] { "cookie", "第三方", "跟踪", "隐私" },
            "阻止网站设置第三方 Cookie（后续里程碑启用）。"),
        K(PreferenceNames.ClearOnExit, typeof(bool), false, PreferencePanel.Privacy, "退出时清除浏览数据",
            new[] { "清除", "退出", "清理", "clear", "exit" },
            "关闭浏览器时自动清除浏览数据（后续里程碑启用）。"),
        K(PreferenceNames.TelemetryEnabled, typeof(bool), false, PreferencePanel.Privacy, "发送使用情况统计",
            new[] { "遥测", "统计", "telemetry", "usage" },
            "允许发送匿名使用情况与崩溃统计。", tierOne: true),
        K(PreferenceNames.PrefetchEnabled, typeof(bool), true, PreferencePanel.Privacy, "预加载网页",
            new[] { "预加载", "预取", "prefetch", "prerender" },
            "预加载可能访问的网页以加快浏览（后续里程碑启用）。"),
        K(PreferenceNames.SafeBrowsingEnabled, typeof(bool), true, PreferencePanel.Privacy, "安全浏览",
            new[] { "安全", "防护", "恶意", "safe", "browsing" },
            "启用危险网站与下载防护（后续里程碑启用）。"),
        K(PreferenceNames.HyperlinkAuditEnabled, typeof(bool), false, PreferencePanel.Privacy, "允许超链接审核",
            new[] { "超链接", "审核", "ping", "audit" },
            "允许网站发送超链接审核（ping）请求（后续里程碑启用）。"),

        // ---- 下载（3）----
        K(PreferenceNames.DownloadDirectory, typeof(string), "", PreferencePanel.Downloads, "下载位置",
            new[] { "下载", "目录", "位置", "路径", "download", "folder" },
            "文件下载后保存的目录；留空则使用系统“下载”文件夹。", tierOne: true),
        K(PreferenceNames.DownloadPromptLocation, typeof(bool), false, PreferencePanel.Downloads, "下载前询问保存位置",
            new[] { "下载", "询问", "保存", "prompt", "location" },
            "每次下载前询问保存位置（下载功能后续里程碑启用）。"),
        K(PreferenceNames.DownloadAutoOpen, typeof(bool), false, PreferencePanel.Downloads, "下载后自动打开",
            new[] { "下载", "自动打开", "auto", "open" },
            "下载完成后自动打开文件（下载功能后续里程碑启用）。"),

        // ---- 语言（3）----
        K(PreferenceNames.AppLocale, typeof(string), "zh-CN", PreferencePanel.Languages, "界面语言",
            new[] { "语言", "界面", "中文", "english", "language", "locale" },
            "选择界面显示语言（本地化后续里程碑启用）。"),
        K(PreferenceNames.SpellcheckEnabled, typeof(bool), true, PreferencePanel.Languages, "启用拼写检查",
            new[] { "拼写", "检查", "spell", "check" },
            "对文本输入启用拼写检查。"),
        K(PreferenceNames.TranslateEnabled, typeof(bool), true, PreferencePanel.Languages, "启用翻译",
            new[] { "翻译", "translate", "translation" },
            "提示翻译外文网页（翻译功能后续里程碑启用）。"),

        // ---- 密码（3）----
        K(PreferenceNames.PasswordSavePrompt, typeof(bool), true, PreferencePanel.Passwords, "提示保存密码",
            new[] { "密码", "保存", "password", "save" },
            "在网站登录后提示保存密码（密码库后续里程碑启用）。"),
        K(PreferenceNames.PasswordAutoSignin, typeof(bool), true, PreferencePanel.Passwords, "自动登录",
            new[] { "密码", "自动登录", "auto", "signin" },
            "使用已保存密码自动登录网站（密码库后续里程碑启用）。"),
        K(PreferenceNames.PasswordLeakCheck, typeof(bool), false, PreferencePanel.Passwords, "检测泄露的密码",
            new[] { "密码", "泄露", "安全", "leak" },
            "检查已保存密码是否出现在数据泄露中（后续里程碑启用）。"),

        // ---- 关于（8，只读）----
        K(PreferenceNames.AboutAppName, typeof(string), "ChromeClone", PreferencePanel.About, "应用名称",
            new[] { "关于", "名称", "about", "name" }, "产品名称。", writable: false),
        K(PreferenceNames.AboutVersion, typeof(string), "", PreferencePanel.About, "版本",
            new[] { "关于", "版本", "version", "about" }, "应用程序版本（运行期填充）。", writable: false),
        K(PreferenceNames.AboutChannel, typeof(string), "dev", PreferencePanel.About, "更新渠道",
            new[] { "关于", "渠道", "channel", "about" }, "当前构建渠道。", writable: false),
        K(PreferenceNames.AboutEngine, typeof(string), "WebView2 / Chromium", PreferencePanel.About, "浏览器内核",
            new[] { "关于", "内核", "引擎", "webview", "engine" }, "底层浏览器引擎。", writable: false),
        K(PreferenceNames.AboutRuntime, typeof(string), ".NET 8", PreferencePanel.About, "运行时",
            new[] { "关于", "运行时", "runtime", "dotnet" }, "托管运行时版本。", writable: false),
        K(PreferenceNames.AboutOs, typeof(string), "Windows", PreferencePanel.About, "操作系统",
            new[] { "关于", "系统", "os", "windows" }, "宿主操作系统。", writable: false),
        K(PreferenceNames.AboutProfilePath, typeof(string), "", PreferencePanel.About, "配置目录",
            new[] { "关于", "配置", "目录", "profile", "path" }, "当前配置目录（运行期填充）。", writable: false),
        K(PreferenceNames.AboutDataPath, typeof(string), "", PreferencePanel.About, "数据文件",
            new[] { "关于", "数据", "数据库", "data", "path" }, "SQLite 数据文件路径（运行期填充）。", writable: false),
    };

    public static IReadOnlyList<PreferenceKey> All { get; } = Keys;

    public static IReadOnlyDictionary<string, PreferenceKey> ByName { get; } =
        Keys.ToDictionary(k => k.Name, StringComparer.Ordinal);

    public static bool IsKnown(string key) => ByName.ContainsKey(key);

    public static PreferenceKey Require(string key) =>
        ByName.TryGetValue(key, out var meta)
            ? meta
            : throw new KeyNotFoundException($"未知偏好键：{key}");

    private static PreferenceKey K(
        string name,
        Type valueType,
        object defaultValue,
        PreferencePanel panel,
        string title,
        string[] keywords,
        string description,
        bool writable = true,
        bool tierOne = false,
        HashSet<string>? allowed = null) =>
        new()
        {
            Name = name,
            ValueType = valueType,
            DefaultValue = defaultValue,
            Panel = panel,
            Title = title,
            Keywords = keywords,
            Description = description,
            IsWritable = writable,
            IsTierOne = tierOne,
            AllowedValues = allowed,
        };
}
