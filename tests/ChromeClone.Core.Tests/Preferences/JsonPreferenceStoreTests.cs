using ChromeClone.Core.Preferences;
using Xunit;

namespace ChromeClone.Core.Tests.Preferences;

/// <summary>
/// 用户层 JSON 存储测试：原子写、跨实例持久化、损坏备份回退、恢复默认不误伤
/// 同目录数据库文件（DoD#4）、导出合法 JSON。每个用例独立临时目录并在结束清理。
/// </summary>
public sealed class JsonPreferenceStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly string _path;

    public JsonPreferenceStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "cc-pref-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "Preferences");
    }

    [Fact]
    public void MissingFile_DoesNotThrowAndIsEmpty()
    {
        var store = new JsonPreferenceStore(_path);
        Assert.False(File.Exists(_path));
        Assert.Empty(store.Keys);
        Assert.False(store.TryGet(PreferenceNames.Theme, out _));
    }

    [Fact]
    public void Set_PersistsAndRoundTripsAcrossInstances()
    {
        var first = new JsonPreferenceStore(_path);
        first.Set(PreferenceNames.Theme, "dark");
        first.Set(PreferenceNames.ZoomPercent, 125);
        first.Set(PreferenceNames.StartupUrls, new[] { "https://a.test", "https://b.test" });

        // 文件必须是合法 JSON（DoD#2）。
        var rawJson = File.ReadAllText(_path);
        Assert.Contains(PreferenceNames.Theme, rawJson);
        System.Text.Json.JsonDocument.Parse(rawJson); // 抛异常即非法 JSON

        var second = new JsonPreferenceStore(_path);
        var service = new PreferenceService(
            new EmptyPolicySource(), new EmptyCommandLineSource(), second);
        Assert.Equal("dark", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal(125, service.Get<int>(PreferenceNames.ZoomPercent));
        Assert.Equal(
            new[] { "https://a.test", "https://b.test" },
            service.Get<string[]>(PreferenceNames.StartupUrls));
    }

    [Fact]
    public void Set_ValueEqualsDefaultRemoved_WritesValidJson()
    {
        var store = new JsonPreferenceStore(_path);
        store.Set(PreferenceNames.Theme, "dark");
        Assert.True(store.Contains(PreferenceNames.Theme));

        store.Remove(PreferenceNames.Theme);
        Assert.False(store.Contains(PreferenceNames.Theme));
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(_path));
    }

    [Fact]
    public void CorruptFile_IsBackedUpAndStoreLoadsEmpty()
    {
        File.WriteAllText(_path, "{ this is not valid json ");

        var store = new JsonPreferenceStore(_path);

        Assert.Empty(store.Keys);
        var backup = Directory.GetFiles(_dir, "Preferences.bad-*");
        Assert.Single(backup);

        // 损坏文件已被移走，原路径可重新正常写入。
        store.Set(PreferenceNames.Theme, "light");
        Assert.True(File.Exists(_path));
    }

    [Fact]
    public void CorruptValueAtKnownKey_FallsBackToDefaultViaService()
    {
        // 合法 JSON 但 zoom 写成字符串，类型不符 → 服务逐层回退到默认 100。
        File.WriteAllText(_path, "{\"" + PreferenceNames.ZoomPercent + "\":\"not-a-number\"}");
        var store = new JsonPreferenceStore(_path);
        var service = new PreferenceService(
            new EmptyPolicySource(), new EmptyCommandLineSource(), store);

        Assert.Equal(100, service.Get<int>(PreferenceNames.ZoomPercent));
        Assert.Equal(PreferenceSource.Default, service.GetSource(PreferenceNames.ZoomPercent));
    }

    [Fact]
    public void Clear_DoesNotTouchSiblingDatabaseFile()
    {
        // 模拟同目录的 SQLite 数据文件，恢复默认绝不能误删（DoD#4）。
        var dbPath = Path.Combine(_dir, "data", "chromeclone.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        File.WriteAllText(dbPath, "pretend-sqlite-bytes");

        var store = new JsonPreferenceStore(_path);
        store.Set(PreferenceNames.Theme, "dark");
        store.Set(PreferenceNames.HomepageUrl, "https://example.test");

        store.Clear();

        Assert.True(File.Exists(dbPath));
        Assert.Equal("pretend-sqlite-bytes", File.ReadAllText(dbPath));
        Assert.Empty(store.Keys);
    }

    [Fact]
    public void Export_WritesIndependentValidJsonWithCurrentValues()
    {
        var store = new JsonPreferenceStore(_path);
        store.Set(PreferenceNames.Theme, "dark");
        store.Set(PreferenceNames.ShowHomeButton, false);

        var exportPath = Path.Combine(_dir, "exports", "config-export.json");
        store.Export(exportPath);

        Assert.True(File.Exists(exportPath));
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(exportPath));
        Assert.True(doc.RootElement.TryGetProperty(PreferenceNames.Theme, out var theme));
        Assert.Equal("dark", theme.GetString());
    }

    [Fact]
    public void BlankFile_DoesNotThrow()
    {
        File.WriteAllText(_path, "   ");
        var store = new JsonPreferenceStore(_path);
        Assert.Empty(store.Keys);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // 清理尽力而为，不因此让测试失败。
        }
    }

    private sealed class EmptyPolicySource : IPolicySource
    {
        public IReadOnlyCollection<string> ManagedKeys => Array.Empty<string>();

        public bool TryGetRaw(string key, out string raw)
        {
            raw = string.Empty;
            return false;
        }
    }

    private sealed class EmptyCommandLineSource : ICommandLineSource
    {
        public bool TryGetRaw(string key, out string raw)
        {
            raw = string.Empty;
            return false;
        }
    }
}
