using System.Windows;
using ChromeClone.Core.Preferences;

namespace ChromeClone.App.Services;

/// <summary>
/// 监听 <see cref="PreferenceService"/> 的主题偏好，即时在浅色/深色资源字典间切换。
/// 两个字典暴露同一套画刷键，控件经 StaticResource/DynamicResource 引用即可整体换肤，
/// 改主题无需重启（DoD#1）。system 选项本期回退为浅色（系统主题跟随留待后续里程碑）。
/// </summary>
public sealed class ThemeManager
{
    private const string LightUri = "Themes/Light.xaml";
    private const string DarkUri = "Themes/Dark.xaml";

    private readonly PreferenceService _preferences;
    private string _appliedTheme = string.Empty;

    public ThemeManager(PreferenceService preferences)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _preferences.Changed += OnPreferencesChanged;
    }

    /// <summary>启动时应用一次当前主题。</summary>
    public void ApplyInitial() => ApplyTheme(_preferences.Get<string>(PreferenceNames.Theme));

    private void OnPreferencesChanged(object? sender, PreferenceChangedEventArgs e)
    {
        if (e.Key is null || e.Key == PreferenceNames.Theme)
        {
            ApplyTheme(_preferences.Get<string>(PreferenceNames.Theme));
        }
    }

    private void ApplyTheme(string theme)
    {
        var normalized = string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "light";
        if (normalized == _appliedTheme)
        {
            return;
        }

        var uri = normalized == "dark" ? DarkUri : LightUri;
        var dictionaries = Application.Current.Resources.MergedDictionaries;

        // 主题字典始终放在合并集合首位，移除旧的再插入新的，保证画刷键唯一且可解析。
        var existing = dictionaries.FirstOrDefault(d =>
            d.Source != null && (d.Source.OriginalString.EndsWith(LightUri) ||
                                 d.Source.OriginalString.EndsWith(DarkUri)));
        if (existing is not null)
        {
            dictionaries.Remove(existing);
        }

        dictionaries.Insert(0, new ResourceDictionary
        {
            Source = new Uri(uri, UriKind.Relative),
        });

        _appliedTheme = normalized;
    }
}
