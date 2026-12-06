using System.IO;
using System.Windows;
using System.Windows.Input;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Search;
using ChromeClone.Engine;

namespace ChromeClone.App;

public partial class MainWindow : Window
{
    private readonly InputClassifier _classifier = new(SearchEngine.Bing);
    private IBrowserView? _browser;
    private bool _suppressAddressSync;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        AddressBox.LostKeyboardFocus += (_, _) => _suppressAddressSync = false;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userDataFolder = Path.Combine(localAppData, "ChromeClone", "User Data");
        var assetFolder = Path.Combine(AppContext.BaseDirectory, "assets");

        _browser = new WebView2BrowserView(userDataFolder, assetFolder);
        _browser.StateChanged += OnBrowserStateChanged;
        _browser.NewTabSearch += OnNewTabSearch;
        WebHost.Children.Add(_browser.Visual);

        try
        {
            await _browser.EnsureCreatedAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "WebView2 初始化失败。请确认已安装 WebView2 Runtime。\n\n" + ex.Message,
                "ChromeClone", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---- Browser -> UI state sync ----

    private void OnBrowserStateChanged(object? sender, NavigationSnapshot snapshot)
    {
        if (_suppressAddressSync)
        {
            return;
        }

        // The local new-tab page is represented by an empty omnibox.
        AddressBox.Text = IsNewTab(snapshot.Url) ? string.Empty : snapshot.Url;
        Title = string.IsNullOrWhiteSpace(snapshot.Title) || IsNewTab(snapshot.Url)
            ? "ChromeClone"
            : snapshot.Title + " - ChromeClone";

        BackButton.IsEnabled = snapshot.CanGoBack;
        ForwardButton.IsEnabled = snapshot.CanGoForward;

        // One button serves as both reload and stop, toggled by loading state.
        ReloadIcon.Visibility = snapshot.IsLoading ? Visibility.Collapsed : Visibility.Visible;
        StopIcon.Visibility = snapshot.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        ReloadStopButton.ToolTip = snapshot.IsLoading ? "停止 (Esc)" : "刷新 (F5)";
    }

    private void OnNewTabSearch(object? sender, string rawText)
    {
        // The new-tab page search box routes through the same classifier.
        var request = _classifier.Classify(rawText);
        _browser?.Navigate(request.Target);
    }

    private static bool IsNewTab(string url) =>
        string.IsNullOrEmpty(url) ||
        url.Contains(WebView2BrowserView.NewTabVirtualHost, StringComparison.OrdinalIgnoreCase);

    // ---- Omnibox ----

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        var request = _classifier.Classify(AddressBox.Text);
        _browser?.Navigate(request.Target);
        Keyboard.ClearFocus();
    }

    private void OnAddressGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Select all so a single click replaces the current URL, like Chrome.
        AddressBox.SelectAll();
        _suppressAddressSync = true;
    }

    // ---- Toolbar buttons ----

    private void OnBackClick(object sender, RoutedEventArgs e) => _browser?.GoBack();

    private void OnForwardClick(object sender, RoutedEventArgs e) => _browser?.GoForward();

    private void OnReloadStopClick(object sender, RoutedEventArgs e)
    {
        if (_browser is null)
        {
            return;
        }

        if (StopIcon.Visibility == Visibility.Visible)
        {
            _browser.Stop();
        }
        else
        {
            _browser.Reload();
        }
    }

    // ---- Window caption controls ----

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaxRestoreClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        // Double-clicking the caption area toggles maximize. Buttons/omnibox opt
        // out of the caption hit-test, so this only fires on empty chrome.
        if (e.ChangedButton == MouseButton.Left && e.GetPosition(this).Y <= 40)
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
        // WindowChrome draws maximized windows slightly off-screen; the 7px
        // inset keeps the border and caption buttons inside the work area.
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
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;

        switch (e.Key)
        {
            case Key.F5 when !ctrl:
                _browser?.Reload();
                e.Handled = true;
                break;
            case Key.R when ctrl:
                _browser?.Reload();
                e.Handled = true;
                break;
            case Key.Escape when !ctrl && !alt:
                _browser?.Stop();
                e.Handled = true;
                break;
            case Key.Left when alt:
                _browser?.GoBack();
                e.Handled = true;
                break;
            case Key.Right when alt:
                _browser?.GoForward();
                e.Handled = true;
                break;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Ensure the WebView2 (and its child processes) is torn down so no
        // process lingers after the window closes (M0 DoD #4).
        _browser?.Dispose();
        base.OnClosed(e);
    }
}
