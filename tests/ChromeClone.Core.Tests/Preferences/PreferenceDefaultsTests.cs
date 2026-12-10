using ChromeClone.Core.Preferences;
using Xunit;

namespace ChromeClone.Core.Tests.Preferences;

/// <summary>锁定 40 键目录的完整性、默认值类型与可写/分级分类，防止元数据被误改。</summary>
public class PreferenceDefaultsTests
{
    [Fact]
    public void Catalog_ContainsExactly40Keys()
    {
        Assert.Equal(40, PreferenceCatalog.All.Count);
    }

    [Fact]
    public void Catalog_KeyNamesAreUniqueAndNonEmpty()
    {
        var names = PreferenceCatalog.All.Select(k => k.Name).ToArray();
        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(names, name => Assert.False(string.IsNullOrWhiteSpace(name)));
    }

    [Fact]
    public void Catalog_DefaultValueRuntimeTypeMatchesDeclaredType()
    {
        foreach (var key in PreferenceCatalog.All)
        {
            Assert.NotNull(key.DefaultValue);
            Assert.Equal(key.ValueType, key.DefaultValue.GetType());
        }
    }

    [Fact]
    public void Catalog_Has32WritableAnd8ReadOnlyAboutKeys()
    {
        Assert.Equal(32, PreferenceCatalog.All.Count(k => k.IsWritable));
        Assert.Equal(8, PreferenceCatalog.All.Count(k => !k.IsWritable));
        Assert.Equal(8, PreferenceCatalog.All.Count(k => k.Panel == PreferencePanel.About));
        Assert.All(
            PreferenceCatalog.All.Where(k => k.Panel == PreferencePanel.About),
            key => Assert.False(key.IsWritable));
    }

    [Fact]
    public void Catalog_TierOneKeysMatchTheWiredSet()
    {
        // 计划 §4 表格逐项 T1 标注 + Tier-1 接线小节实际覆盖的 13 个即时生效键。
        Assert.Equal(13, PreferenceCatalog.All.Count(k => k.IsTierOne));
    }

    [Fact]
    public void Catalog_EveryKeyHasTitleAndKeywords()
    {
        Assert.All(PreferenceCatalog.All, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(key.Title));
            Assert.NotEmpty(key.Keywords);
        });
    }

    [Theory]
    [InlineData(PreferenceNames.Theme, "light")]
    [InlineData(PreferenceNames.FontSize, "medium")]
    [InlineData(PreferenceNames.StartupAction, "newtab")]
    [InlineData(PreferenceNames.DefaultSearchEngine, "bing")]
    public void Catalog_EnumDefaultIsInsideAllowedValues(string keyName, string expectedDefault)
    {
        var key = PreferenceCatalog.Require(keyName);
        Assert.NotNull(key.AllowedValues);
        Assert.Equal(expectedDefault, key.DefaultValue);
        Assert.Contains((string)key.DefaultValue, key.AllowedValues!);
    }

    [Fact]
    public void Require_UnknownKeyThrows()
    {
        Assert.Throws<KeyNotFoundException>(() => PreferenceCatalog.Require("not.a.real.key"));
        Assert.False(PreferenceCatalog.IsKnown("not.a.real.key"));
        Assert.True(PreferenceCatalog.IsKnown(PreferenceNames.Theme));
    }
}
