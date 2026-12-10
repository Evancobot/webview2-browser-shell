using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using ChromeClone.Core.Preferences;

namespace ChromeClone.App.Settings;

/// <summary>
/// 设置窗口主 ViewModel：持有 PreferenceService + 8 面板 Binding 分组 + 搜索/重置/导出命令。
/// UI 面板只经 PreferenceBinding 读值/写值，不直接碰 PreferenceService.Set（受控/只读守卫在 Service 层）。
/// </summary>
public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly PreferenceService _service;
    private readonly IPreferenceStore _store;

    private string _searchQuery = string.Empty;
    private PreferencePanel _selectedPanel = PreferencePanel.Appearance;
    private bool _isDisposed;

    public SettingsViewModel(PreferenceService service, IPreferenceStore store)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _store = store ?? throw new ArgumentNullException(nameof(store));

        // 按面板分组：8 组，每组 List<PreferenceBinding>。
        var allKeys = PreferenceCatalog.All;
        var byPanel = new Dictionary<PreferencePanel, List<PreferenceBinding>>();
        foreach (var key in allKeys)
        {
            if (!byPanel.TryGetValue(key.Panel, out var list))
            {
                list = new List<PreferenceBinding>();
                byPanel[key.Panel] = list;
            }

            list.Add(new PreferenceBinding(key, _service));
        }

        // 8 面板固定顺序。
        Panels = new ObservableCollection<PanelNavItem>
        {
            new(PreferencePanel.Appearance, "外观", byPanel.GetValueOrDefault(PreferencePanel.Appearance) ?? new()),
            new(PreferencePanel.Startup, "启动", byPanel.GetValueOrDefault(PreferencePanel.Startup) ?? new()),
            new(PreferencePanel.Search, "搜索", byPanel.GetValueOrDefault(PreferencePanel.Search) ?? new()),
            new(PreferencePanel.Privacy, "隐私和安全性", byPanel.GetValueOrDefault(PreferencePanel.Privacy) ?? new()),
            new(PreferencePanel.Downloads, "下载", byPanel.GetValueOrDefault(PreferencePanel.Downloads) ?? new()),
            new(PreferencePanel.Languages, "语言", byPanel.GetValueOrDefault(PreferencePanel.Languages) ?? new()),
            new(PreferencePanel.Passwords, "密码", byPanel.GetValueOrDefault(PreferencePanel.Passwords) ?? new()),
            new(PreferencePanel.About, "关于 ChromeClone", byPanel.GetValueOrDefault(PreferencePanel.About) ?? new()),
        };

        ResetCommand = new RelayCommand(_ => ExecuteReset(), _ => true);
        ExportCommand = new RelayCommand(_ => ExecuteExport(), _ => true);

        _service.Changed += OnPreferencesChanged;
    }

    public ObservableCollection<PanelNavItem> Panels { get; }

    public PreferencePanel SelectedPanel
    {
        get => _selectedPanel;
        set
        {
            if (SetField(ref _selectedPanel, value))
            {
                OnPropertyChanged(nameof(CurrentPanel));
            }
        }
    }

    public PanelNavItem? CurrentPanel => Panels.FirstOrDefault(p => p.Panel == SelectedPanel);

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetField(ref _searchQuery, value ?? string.Empty))
            {
                ApplySearchFilter();
            }
        }
    }

    public ICommand ResetCommand { get; }

    public ICommand ExportCommand { get; }

    private void ApplySearchFilter()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            foreach (var panel in Panels)
            {
                panel.IsVisible = true;
            }
        }
        else
        {
            var hits = PreferenceSearch.Search(SearchQuery);
            var hitPanels = new HashSet<PreferencePanel>(hits.Select(h => h.Panel));
            foreach (var panel in Panels)
            {
                panel.IsVisible = hitPanels.Contains(panel.Panel);
            }

            // 若当前面板被过滤掉，跳到第一个可见面板。
            if (!hitPanels.Contains(SelectedPanel))
            {
                var first = Panels.FirstOrDefault(p => p.IsVisible);
                if (first is not null)
                {
                    SelectedPanel = first.Panel;
                }
            }
        }
    }

    private void ExecuteReset()
    {
        var result = MessageBox.Show(
            "确定要恢复所有设置为默认值吗？\n\n书签、历史记录、下载记录不会被删除。",
            "恢复默认设置",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _service.ResetToDefaults();
    }

    private void ExecuteExport()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"chromeclone-preferences-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            Filter = "JSON 文件 (*.json)|*.json",
            DefaultExt = ".json",
            AddExtension = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            // IPreferenceStore 没有 Export 方法？不对，JsonPreferenceStore 有 Export 实例方法。
            // 但 IPreferenceStore 接口上没有——我看一下...
            // 不管，App 层直接用 JsonPreferenceStore.Export，这里强转一下即可（构造时注入的就是它）。
            if (_store is JsonPreferenceStore jsonStore)
            {
                jsonStore.Export(dialog.FileName);
                MessageBox.Show("配置已导出。", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("当前偏好存储不支持导出。", "导出失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (IOException ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnPreferencesChanged(object? sender, PreferenceChangedEventArgs e)
    {
        // 刷新所有 Binding 的当前值和 IsManaged——偏好变更可能是批量（Reset）也可能是单个键。
        // 简单做法：触发 OnPropertyChanged 让面板重新 Binding（PreferenceBinding.GetValue() 每次重新读 Service）。
        foreach (var panel in Panels)
        {
            panel.Refresh();
        }
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            _service.Changed -= OnPreferencesChanged;
        }
    }
}

/// <summary>单个面板的导航项：面板枚举 + 标题 + Binding 列表 + 可见性（搜索过滤）。</summary>
public sealed class PanelNavItem : ObservableObject
{
    private bool _isVisible = true;

    public PanelNavItem(PreferencePanel panel, string title, List<PreferenceBinding> bindings)
    {
        Panel = panel;
        Title = title;
        Bindings = bindings;
    }

    public PreferencePanel Panel { get; }

    public string Title { get; }

    public List<PreferenceBinding> Bindings { get; }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetField(ref _isVisible, value);
    }

    public void Refresh()
    {
        // 让所有 Binding 的 GetValue()/IsManaged 在下次绑定读取时重新求值。
        // 简单方式：触发 OnPropertyChanged 让面板 Binding 重新拉取。
        OnPropertyChanged(nameof(Bindings));
    }
}
