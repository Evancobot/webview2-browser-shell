using System.Windows;
using ChromeClone.Core.Preferences;
using ChromeClone.App.Services;

namespace ChromeClone.App.Settings;

/// <summary>
/// 设置窗口宿主：左侧 8 面板导航 + 顶部搜索 + 右侧面板内容 + 底部恢复/导出按钮。
/// 窗口构造后通过 Loaded 事件从 MainWindow 接收 PreferenceService + IPreferenceStore 构造 SettingsViewModel。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly PreferenceService _preferences;
    private readonly IPreferenceStore _store;

    public SettingsWindow(PreferenceService preferences, IPreferenceStore store)
    {
        InitializeComponent();
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        DataContext = new SettingsViewModel(_preferences, _store);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }

        base.OnClosed(e);
    }
}
