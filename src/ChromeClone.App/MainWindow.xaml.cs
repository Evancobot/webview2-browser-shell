using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using ChromeClone.Core.Session;
using ChromeClone.Core.Tabs;
using ChromeClone.Engine;

namespace ChromeClone.App;

public partial class MainWindow : Window
{
    private const string SessionFileName = "snapshot.json";

    private readonly InputClassifier _classifier = new(SearchEngine.Bing);
    private readonly ObservableCollection<TabViewModel> _tabs = new();
    private readonly ClosedTabRegistry _closedTabs = new();
    private readonly DispatcherTimer _saveTimer;
    private readonly Dictionary<TabViewModel, Border> _tabChrome = new();

    private IBrowserViewFactory? _viewFactory;
    private SessionStore? _sessionStore;
    private TabViewModel? _activeTab;
    private bool _suppressAddressSync;
    private bool _isClosing;
    private Border? _newTabButton;

    // Drag-reorder state.
    private TabViewModel? _dragTab;
    private Point _dragStart;
    private bool _dragArmed;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        AddressBox.LostKeyboardFocus += (_, _) => _suppressAddressSync = false;

        // Debounce session writes so rapid tab/URL changes don't thrash disk.
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveSession(cleanExit: false);
        };
    }

    private TabViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (_activeTab == value)
            {
                return;
            }

            if (_activeTab is not null)
            {
                _activeTab.IsActive = false;
            }

            _activeTab = value;

            if (_activeTab is not null)
            {
                _activeTab.IsActive = true;
                ApplyActiveTabChrome(_activeTab);
                SyncToolbarFromActive();
            }

            UpdateTabStripSelection();
            ScheduleSave();
        }
    }

    // ---- Startup / session restore ----

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userDataFolder = System.IO.Path.Combine(localAppData, "ChromeClone", "User Data");
        var assetFolder = System.IO.Path.Combine(AppContext.BaseDirectory, "assets");
        var sessionFolder = System.IO.Path.Combine(userDataFolder, "Sessions");
        _sessionStore = new SessionStore(System.IO.Path.Combine(sessionFolder, SessionFileName));

        IWebView2EnvironmentFactory envFactory = new WebView2EnvironmentFactory(userDataFolder);
        _viewFactory = new BrowserViewFactory(envFactory, assetFolder);

        BuildNewTabButton();

        var restored = _sessionStore.Load();
        if (restored is not null)
        {
            // Mark this run dirty immediately; only a graceful close flips it clean.
            SaveSession(cleanExit: false);

            foreach (var closed in restored.RecentlyClosed)
            {
                _closedTabs.Push(SessionStore.FromSnapshot(closed));
            }

            foreach (var snap in restored.Tabs)
            {
                await CreateTabAsync(initialUrl: snap.IsNewTab ? null : snap.Url);
            }

            var index = Math.Clamp(restored.ActiveTabIndex, 0, _tabs.Count - 1);
            ActiveTab = _tabs[index];

            if (!restored.LastExitClean)
            {
                var restoredCount = restored.Tabs.Count;
                MessageBox.Show(this,
                    $"检测到上次未正常退出，已尝试恢复 {restoredCount} 个标签页。",
                    "页面恢复", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        else
        {
            await CreateTabAsync();
        }
    }

    // ---- Tab lifecycle ----

    private async Task<TabViewModel> CreateTabAsync(string? initialUrl = null, bool activate = true)
    {
        if (_viewFactory is null)
        {
            throw new InvalidOperationException("View factory not initialized.");
        }

        var view = _viewFactory.Create();
        var tab = new TabViewModel(view);
        tab.NewTabSearchRequested += OnTabNewTabSearch;

        _tabs.Add(tab);
        WebHost.Children.Add(view.Visual);
        BuildTabChrome(tab);

        try
        {
            await view.EnsureCreatedAsync();
            if (!string.IsNullOrWhiteSpace(initialUrl))
            {
                view.Navigate(initialUrl);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "WebView2 初始化失败。请确认已安装 WebView2 Runtime。\n\n" + ex.Message,
                "ChromeClone", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        tab.PropertyChanged += OnTabPropertyChanged;

        if (activate || _tabs.Count == 1)
        {
            ActiveTab = tab;
        }

        ScheduleSave();
        return tab;
    }

    private void CloseTab(TabViewModel tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        // Record for Ctrl+Shift+T unless it was still a blank new-tab page.
        if (!tab.IsNewTab && !string.IsNullOrWhiteSpace(tab.Url))
        {
            _closedTabs.Push(new ClosedTabEntry(tab.Title, tab.Url, DateTimeOffset.UtcNow));
        }

        var wasActive = ReferenceEquals(_activeTab, tab);

        _tabs.Remove(tab);
        TabPanel.Children.Remove(_tabChrome[tab]);
        _tabChrome.Remove(tab);
        WebHost.Children.Remove(tab.View.Visual);
        tab.PropertyChanged -= OnTabPropertyChanged;
        tab.NewTabSearchRequested -= OnTabNewTabSearch;
        tab.Dispose();

        if (_tabs.Count == 0)
        {
            Close();
            return;
        }

        if (wasActive)
        {
            var nextIndex = Math.Min(index, _tabs.Count - 1);
            ActiveTab = _tabs[nextIndex];
        }

        ScheduleSave();
    }

    private void ReopenLastClosedTab()
    {
        var entry = _closedTabs.Reopen();
        if (entry is null)
        {
            return;
        }

        _ = CreateTabAsync(entry.Url);
    }

    // ---- Self-drawn tab strip ----

    private void BuildNewTabButton()
    {
        var plus = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M12 6 L12 18 M6 12 L18 12"),
            Stroke = (Brush)FindResource("ChromeTextBrush"),
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 14,
            Height = 14,
            IsHitTestVisible = false,
        };

        _newTabButton = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Margin = new Thickness(4, 2, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = plus,
            ToolTip = "新建标签 (Ctrl+T)",
            Background = Brushes.Transparent,
        };
        _newTabButton.MouseLeftButtonUp += (_, _) => _ = CreateTabAsync();
        _newTabButton.MouseEnter += (_, _) => _newTabButton.Background = (Brush)FindResource("ChromeCaptionHoverBrush");
        _newTabButton.MouseLeave += (_, _) => _newTabButton.Background = Brushes.Transparent;
        TabPanel.Children.Add(_newTabButton);
    }

    private void BuildTabChrome(TabViewModel tab)
    {
        var title = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(10, 0, 4, 0),
            Foreground = (Brush)FindResource("ChromeTextBrush"),
            FontSize = 13,
        };
        title.SetBinding(TextBlock.TextProperty,
            new System.Windows.Data.Binding(nameof(TabViewModel.DisplayTitle)) { Source = tab });

        var closeGlyph = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M5 5 L13 13 M13 5 L5 13"),
            Stroke = (Brush)FindResource("ChromeTextBrush"),
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 10,
            Height = 10,
            IsHitTestVisible = false,
        };
        var closeButton = new Button
        {
            Style = (Style)FindResource("TabCircleButton"),
            Content = closeGlyph,
            Tag = tab,
            ToolTip = "关闭标签 (Ctrl+W)",
            Margin = new Thickness(2, 0, 4, 0),
        };
        closeButton.Click += (_, _) => CloseTab(tab);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(title, 0);
        Grid.SetColumn(closeButton, 1);
        grid.Children.Add(title);
        grid.Children.Add(closeButton);

        var border = new Border
        {
            Style = (Style)FindResource("TabStripItem"),
            Child = grid,
            Tag = tab,
            ContextMenu = BuildTabContextMenu(),
        };

        // Whole-tab interactions: click to activate, middle-click to close, drag to reorder.
        border.MouseLeftButtonDown += OnTabMouseLeftButtonDown;
        border.MouseMove += OnTabMouseMove;
        border.MouseLeftButtonUp += OnTabMouseLeftButtonUp;
        border.MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                CloseTab(tab);
                e.Handled = true;
            }
        };

        _tabChrome[tab] = border;

        // Keep the "+" button as the last strip element.
        var insertIndex = _newTabButton is null
            ? TabPanel.Children.Count
            : Math.Max(0, TabPanel.Children.Count - 1);
        TabPanel.Children.Insert(insertIndex, border);
    }

    private void ApplyActiveTabChrome(TabViewModel tab)
    {
        foreach (var pair in _tabChrome)
        {
            pair.Value.Background = ReferenceEquals(pair.Key, tab)
                ? (Brush)FindResource("ChromeFieldBrush")
                : Brushes.Transparent;
        }
    }

    private void UpdateTabStripSelection()
    {
        if (_activeTab is null)
        {
            return;
        }

        ApplyActiveTabChrome(_activeTab);
    }

    // ---- Drag to reorder ----

    private void OnTabMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border border || border.Tag is not TabViewModel tab)
        {
            return;
        }

        ActiveTab = tab;
        _dragTab = tab;
        _dragStart = e.GetPosition(TabPanel);
        _dragArmed = false;
    }

    private void OnTabMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTab is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(TabPanel);
        if (!_dragArmed &&
            Math.Abs(pos.X - _dragStart.X) > SystemParameters.MinimumHorizontalDragDistance)
        {
            _dragArmed = true;
        }

        if (!_dragArmed)
        {
            return;
        }

        ReorderTabs(_dragTab, pos.X);
    }

    private void OnTabMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragTab = null;
        _dragArmed = false;
    }

    private void ReorderTabs(TabViewModel dragged, double pointerX)
    {
        // Find the tab whose center the pointer has crossed.
        foreach (var child in TabPanel.Children.OfType<Border>())
        {
            if (child.Tag is not TabViewModel other || ReferenceEquals(other, dragged))
            {
                continue;
            }

            var center = child.TransformToAncestor(TabPanel)
                .Transform(new Point(child.ActualWidth / 2, child.ActualHeight / 2)).X;
            var draggedIndex = _tabs.IndexOf(dragged);
            var otherIndex = _tabs.IndexOf(other);

            if ((pointerX < center && draggedIndex > otherIndex) ||
                (pointerX > center && draggedIndex < otherIndex))
            {
                _tabs.Move(draggedIndex, otherIndex);

                var draggedChrome = _tabChrome[dragged];
                TabPanel.Children.Remove(draggedChrome);
                var visualIndex = Math.Min(otherIndex, TabPanel.Children.Count - 1);
                TabPanel.Children.Insert(visualIndex, draggedChrome);
                ScheduleSave();
                break;
            }
        }
    }

    // ---- Toolbar follows the active tab ----

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _activeTab))
        {
            return;
        }

        if (e.PropertyName is nameof(TabViewModel.Url) or nameof(TabViewModel.Title)
            or nameof(TabViewModel.IsLoading) or nameof(TabViewModel.CanGoBack)
            or nameof(TabViewModel.CanGoForward) or nameof(TabViewModel.IsNewTab))
        {
            SyncToolbarFromActive();
        }

        if (e.PropertyName is nameof(TabViewModel.Url) or nameof(TabViewModel.Title))
        {
            ScheduleSave();
        }
    }

    private void SyncToolbarFromActive()
    {
        if (_activeTab is null)
        {
            return;
        }

        if (!_suppressAddressSync)
        {
            AddressBox.Text = _activeTab.Url;
        }

        Title = _activeTab.IsNewTab || string.IsNullOrWhiteSpace(_activeTab.Title)
            ? "ChromeClone"
            : _activeTab.Title + " - ChromeClone";

        BackButton.IsEnabled = _activeTab.CanGoBack;
        ForwardButton.IsEnabled = _activeTab.CanGoForward;

        ReloadIcon.Visibility = _activeTab.IsLoading ? Visibility.Collapsed : Visibility.Visible;
        StopIcon.Visibility = _activeTab.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        ReloadStopButton.ToolTip = _activeTab.IsLoading ? "停止 (Esc)" : "刷新 (F5)";
    }

    private void OnTabNewTabSearch(object? sender, string rawText)
    {
        if (sender is not TabViewModel tab)
        {
            return;
        }

        ActiveTab = tab;
        var request = _classifier.Classify(rawText);
        tab.View.Navigate(request.Target);
    }

    // ---- Omnibox ----

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _activeTab is null)
        {
            return;
        }

        e.Handled = true;
        var request = _classifier.Classify(AddressBox.Text);
        _activeTab.View.Navigate(request.Target);
        Keyboard.ClearFocus();
    }

    private void OnAddressGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressBox.SelectAll();
        _suppressAddressSync = true;
    }

    // ---- Toolbar buttons ----

    private void OnBackClick(object sender, RoutedEventArgs e) => _activeTab?.View.GoBack();

    private void OnForwardClick(object sender, RoutedEventArgs e) => _activeTab?.View.GoForward();

    private void OnReloadStopClick(object sender, RoutedEventArgs e)
    {
        if (_activeTab is null)
        {
            return;
        }

        if (StopIcon.Visibility == Visibility.Visible)
        {
            _activeTab.View.Stop();
        }
        else
        {
            _activeTab.View.Reload();
        }
    }

    // ---- Context menu ----

    private ContextMenu BuildTabContextMenu()
    {
        var reopen = new MenuItem { Header = "重新打开已关闭的标签 (Ctrl+Shift+T)" };
        reopen.Click += (_, _) => ReopenLastClosedTab();

        var close = new MenuItem { Header = "关闭标签 (Ctrl+W)" };
        close.Click += (_, _) =>
        {
            if (_activeTab is not null)
            {
                CloseTab(_activeTab);
            }
        };

        var menu = new ContextMenu();
        menu.Items.Add(reopen);
        menu.Items.Add(close);
        return menu;
    }

    // ---- Window caption controls ----

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaxRestoreClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.GetPosition(this).Y <= 80)
        {
            ToggleMaximize();
            e.Handled = true;
        }

        base.OnMouseDoubleClick(e);
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnWindowStateChanged(object sender, EventArgs e)
    {
        RootBorder.Margin = WindowState == WindowState.Maximized
            ? new Thickness(7)
            : new Thickness(0);
        UpdateMaximizeIcons();
    }

    private void UpdateMaximizeIcons()
    {
        var maximized = WindowState == WindowState.Maximized;
        MaxIcon.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreIcon.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
        MaxRestoreButton.ToolTip = maximized ? "向下还原" : "最大化";
    }

    // ---- Keyboard shortcuts ----

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;

        switch (e.Key)
        {
            case Key.T when ctrl && !shift:
                _ = CreateTabAsync();
                e.Handled = true;
                break;
            case Key.W when ctrl && !shift:
                if (_activeTab is not null)
                {
                    CloseTab(_activeTab);
                }
                e.Handled = true;
                break;
            case Key.T when ctrl && shift:
                ReopenLastClosedTab();
                e.Handled = true;
                break;
            case Key.Tab when ctrl:
                CycleTab(forward: !shift);
                e.Handled = true;
                break;
            case Key.F5 when !ctrl:
                _activeTab?.View.Reload();
                e.Handled = true;
                break;
            case Key.R when ctrl:
                _activeTab?.View.Reload();
                e.Handled = true;
                break;
            case Key.Escape when !ctrl && !alt:
                _activeTab?.View.Stop();
                e.Handled = true;
                break;
            case Key.Left when alt:
                _activeTab?.View.GoBack();
                e.Handled = true;
                break;
            case Key.Right when alt:
                _activeTab?.View.GoForward();
                e.Handled = true;
                break;
        }

        base.OnPreviewKeyDown(e);
    }

    private void CycleTab(bool forward)
    {
        if (_tabs.Count < 2 || _activeTab is null)
        {
            return;
        }

        var i = _tabs.IndexOf(_activeTab);
        i = forward
            ? (i + 1) % _tabs.Count
            : (i - 1 + _tabs.Count) % _tabs.Count;
        ActiveTab = _tabs[i];
    }

    // ---- Session persistence ----

    private void ScheduleSave()
    {
        if (_sessionStore is null || _isClosing)
        {
            return;
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSession(bool cleanExit)
    {
        if (_sessionStore is null || _viewFactory is null)
        {
            return;
        }

        var activeIndex = _activeTab is null ? -1 : _tabs.IndexOf(_activeTab);
        var snapshot = new SessionSnapshot
        {
            SavedAt = DateTimeOffset.UtcNow,
            LastExitClean = cleanExit,
            // Clamp to a valid slot; -1 can appear transiently while the last tab is closing.
            ActiveTabIndex = activeIndex < 0 ? 0 : activeIndex,
            Tabs = _tabs.Select(t => new TabSnapshot
            {
                Id = t.Id,
                Url = t.Url,
                Title = t.Title,
                IsNewTab = t.IsNewTab,
            }).ToList(),
            RecentlyClosed = _closedTabs.Entries.Select(SessionStore.ToSnapshot).ToList(),
        };

        try
        {
            _sessionStore.Save(snapshot);
        }
        catch (IOException)
        {
            // A failed session write must never crash the browser itself.
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosing = true;
        _saveTimer.Stop();

        // Graceful shutdown: persist the final session and flag a clean exit so
        // the next launch does not show the crash-restore prompt.
        SaveSession(cleanExit: true);

        foreach (var tab in _tabs)
        {
            tab.Dispose();
        }

        _tabs.Clear();
        _tabChrome.Clear();
        base.OnClosed(e);
    }
}
