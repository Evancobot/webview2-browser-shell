using System.Windows;
using System.Windows.Controls;
using ChromeClone.Core.Preferences;
using ChromeClone.App.Settings.Panels;

namespace ChromeClone.App.Settings;

/// <summary>
/// 按 PanelNavItem.Panel 枚举选择对应面板 UserControl 的 DataTemplate。
/// 8 面板各占一个模板，在 SettingsWindow.Resources 里注册。
/// </summary>
public sealed class PanelTemplateSelector : DataTemplateSelector
{
    public DataTemplate? AppearanceTemplate { get; set; }
    public DataTemplate? StartupTemplate { get; set; }
    public DataTemplate? SearchTemplate { get; set; }
    public DataTemplate? PrivacyTemplate { get; set; }
    public DataTemplate? DownloadsTemplate { get; set; }
    public DataTemplate? LanguagesTemplate { get; set; }
    public DataTemplate? PasswordsTemplate { get; set; }
    public DataTemplate? AboutTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        if (item is PanelNavItem nav)
        {
            return nav.Panel switch
            {
                PreferencePanel.Appearance => AppearanceTemplate,
                PreferencePanel.Startup => StartupTemplate,
                PreferencePanel.Search => SearchTemplate,
                PreferencePanel.Privacy => PrivacyTemplate,
                PreferencePanel.Downloads => DownloadsTemplate,
                PreferencePanel.Languages => LanguagesTemplate,
                PreferencePanel.Passwords => PasswordsTemplate,
                PreferencePanel.About => AboutTemplate,
                _ => base.SelectTemplate(item, container),
            };
        }

        return base.SelectTemplate(item, container);
    }
}
