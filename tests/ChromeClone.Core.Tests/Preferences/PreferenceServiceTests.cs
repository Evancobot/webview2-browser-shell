using ChromeClone.Core.Preferences;
using Xunit;

namespace ChromeClone.Core.Tests.Preferences;

/// <summary>
/// 四层覆盖链（策略 &gt; 命令行 &gt; 用户 &gt; 默认）的确定性测试。
/// 注册表/命令行均用内存 Fake，保证 Core 零平台依赖、可在任意环境运行。
/// </summary>
public class PreferenceServiceTests
{
    private sealed class FakePolicySource : IPolicySource
    {
        private readonly Dictionary<string, string> _raw = new(StringComparer.Ordinal);

        public IReadOnlyCollection<string> ManagedKeys => _raw.Keys;

        public bool TryGetRaw(string key, out string raw) => _raw.TryGetValue(key, out raw!);

        public void Set(string key, string rawJson) => _raw[key] = rawJson;
    }

    private sealed class FakeCommandLineSource : ICommandLineSource
    {
        private readonly Dictionary<string, string> _raw = new(StringComparer.Ordinal);

        public bool TryGetRaw(string key, out string raw) => _raw.TryGetValue(key, out raw!);

        public void Set(string key, string rawJson) => _raw[key] = rawJson;
    }

    private static PreferenceService Build(
        out FakePolicySource policy,
        out FakeCommandLineSource commandLine,
        out InMemoryPreferenceStore store)
    {
        policy = new FakePolicySource();
        commandLine = new FakeCommandLineSource();
        store = new InMemoryPreferenceStore();
        return new PreferenceService(policy, commandLine, store);
    }

    [Fact]
    public void Get_WithoutAnyOverride_ReturnsCatalogDefault()
    {
        var service = Build(out _, out _, out _);
        Assert.Equal("light", service.Get<string>(PreferenceNames.Theme));
        Assert.True(service.Get<bool>(PreferenceNames.ShowHomeButton));
        Assert.Equal("bing", service.Get<string>(PreferenceNames.DefaultSearchEngine));
        Assert.Equal(100, service.Get<int>(PreferenceNames.ZoomPercent));
        Assert.Empty(service.Get<string[]>(PreferenceNames.StartupUrls));
    }

    [Fact]
    public void Get_UserOverride_BeatsDefault()
    {
        var service = Build(out _, out _, out var store);
        store.Set(PreferenceNames.Theme, "dark");
        Assert.Equal("dark", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal(PreferenceSource.User, service.GetSource(PreferenceNames.Theme));
    }

    [Fact]
    public void Get_CommandLine_BeatsUserAndDefault()
    {
        var service = Build(out _, out var commandLine, out var store);
        store.Set(PreferenceNames.Theme, "dark");
        commandLine.Set(PreferenceNames.Theme, "\"system\"");
        Assert.Equal("system", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal(PreferenceSource.CommandLine, service.GetSource(PreferenceNames.Theme));
    }

    [Fact]
    public void Get_Policy_BeatsAllLayers()
    {
        var service = Build(out var policy, out var commandLine, out var store);
        store.Set(PreferenceNames.DefaultSearchEngine, "baidu");
        commandLine.Set(PreferenceNames.DefaultSearchEngine, "\"google\"");
        policy.Set(PreferenceNames.DefaultSearchEngine, "\"duckduckgo\"");
        Assert.Equal("duckduckgo", service.Get<string>(PreferenceNames.DefaultSearchEngine));
        Assert.Equal(PreferenceSource.Policy, service.GetSource(PreferenceNames.DefaultSearchEngine));
    }

    [Fact]
    public void Get_BadPolicyValue_FallsBackToNextLayer()
    {
        var service = Build(out var policy, out var commandLine, out var store);
        policy.Set(PreferenceNames.Theme, "\"neon\""); // 不在白名单
        commandLine.Set(PreferenceNames.Theme, "\"dark\"");
        Assert.Equal("dark", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal(PreferenceSource.CommandLine, service.GetSource(PreferenceNames.Theme));

        // 策略与命令行都坏时回退用户层。
        policy.Set(PreferenceNames.Theme, "12345"); // 类型不符
        commandLine.Set(PreferenceNames.Theme, "not-json-garbage");
        store.Set(PreferenceNames.Theme, "light");
        Assert.Equal("light", service.Get<string>(PreferenceNames.Theme));
    }

    [Fact]
    public void Get_AllLayersInvalid_FallsBackToDefaultWithoutThrowing()
    {
        var service = Build(out var policy, out _, out var store);
        policy.Set(PreferenceNames.ZoomPercent, "\"not-a-number\"");
        store.Set(PreferenceNames.ZoomPercent, "garbage");
        Assert.Equal(100, service.Get<int>(PreferenceNames.ZoomPercent));
        Assert.Equal(PreferenceSource.Default, service.GetSource(PreferenceNames.ZoomPercent));
    }

    [Fact]
    public void Get_BoolRawJson_ParsesFromPolicyAndCommandLine()
    {
        var service = Build(out var policy, out var commandLine, out _);
        policy.Set(PreferenceNames.TelemetryEnabled, "true");
        Assert.True(service.Get<bool>(PreferenceNames.TelemetryEnabled));

        commandLine.Set(PreferenceNames.ShowHomeButton, "false");
        Assert.False(service.Get<bool>(PreferenceNames.ShowHomeButton));
    }

    [Fact]
    public void Get_StringArrayRawJson_ParsesFromPolicy()
    {
        var service = Build(out var policy, out _, out _);
        policy.Set(PreferenceNames.StartupUrls, "[\"https://a.test\",\"https://b.test\"]");
        var urls = service.Get<string[]>(PreferenceNames.StartupUrls);
        Assert.Equal(new[] { "https://a.test", "https://b.test" }, urls);
    }

    [Fact]
    public void IsManaged_TrueOnlyWhenPolicyProvidesAValidValue()
    {
        var service = Build(out var policy, out _, out _);
        Assert.False(service.IsManaged(PreferenceNames.Theme));
        policy.Set(PreferenceNames.Theme, "\"dark\"");
        Assert.True(service.IsManaged(PreferenceNames.Theme));
    }

    [Fact]
    public void Set_ManagedKey_ThrowsAndDoesNotWriteUserStore()
    {
        var service = Build(out var policy, out _, out var store);
        policy.Set(PreferenceNames.Theme, "\"dark\"");
        Assert.Throws<InvalidOperationException>(() => service.Set(PreferenceNames.Theme, "light"));
        Assert.False(store.Contains(PreferenceNames.Theme));
    }

    [Fact]
    public void Set_ReadOnlyAboutKey_Throws()
    {
        var service = Build(out _, out _, out _);
        Assert.Throws<InvalidOperationException>(
            () => service.Set(PreferenceNames.AboutVersion, "9.9.9"));
    }

    [Fact]
    public void Set_InvalidEnumValue_ThrowsAndDoesNotWrite()
    {
        var service = Build(out _, out _, out var store);
        Assert.Throws<PreferenceValueException>(() => service.Set(PreferenceNames.Theme, "neon"));
        Assert.False(store.Contains(PreferenceNames.Theme));
    }

    [Fact]
    public void Set_ValidValue_RaisesChangedAndPersists()
    {
        var service = Build(out _, out _, out var store);
        string? changedKey = null;
        service.Changed += (_, args) => changedKey = args.Key;

        service.Set(PreferenceNames.Theme, "dark");

        Assert.Equal(PreferenceNames.Theme, changedKey);
        Assert.Equal("dark", store.TryGet(PreferenceNames.Theme, out var v) ? v : null);
    }

    [Fact]
    public void Set_ValueEqualsDefault_RemovesUserKeyAndStillRaisesChanged()
    {
        var service = Build(out _, out _, out var store);
        store.Set(PreferenceNames.Theme, "dark");
        var raised = false;
        service.Changed += (_, _) => raised = true;

        service.Set(PreferenceNames.Theme, "light"); // light 即默认

        Assert.False(store.Contains(PreferenceNames.Theme));
        Assert.True(raised);
        Assert.Equal("light", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal(PreferenceSource.Default, service.GetSource(PreferenceNames.Theme));
    }

    [Fact]
    public void ResetToDefaults_ClearsUserStoreAndRaisesBatchChanged()
    {
        var service = Build(out _, out _, out var store);
        store.Set(PreferenceNames.Theme, "dark");
        store.Set(PreferenceNames.HomepageUrl, "https://example.test");

        string? changedKey = "sentinel";
        service.Changed += (_, args) => changedKey = args.Key;
        service.ResetToDefaults();

        Assert.Empty(store.Keys);
        Assert.Null(changedKey); // 批量变化事件 Key 为 null
        Assert.Equal("light", service.Get<string>(PreferenceNames.Theme));
        Assert.Equal("https://www.bing.com", service.Get<string>(PreferenceNames.HomepageUrl));
    }

    [Fact]
    public void GetValue_NonGeneric_ReturnsCorrectRuntimeType()
    {
        var service = Build(out _, out _, out var store);
        store.Set(PreferenceNames.ZoomPercent, 125);
        var value = service.GetValue(PreferenceNames.ZoomPercent);
        Assert.IsType<int>(value);
        Assert.Equal(125, value);
    }
}
