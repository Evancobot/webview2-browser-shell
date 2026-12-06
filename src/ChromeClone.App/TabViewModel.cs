using System.Windows;
using System.Windows.Media;
using ChromeClone.Core.Navigation;
using ChromeClone.Engine;

namespace ChromeClone.App;

/// <summary>
/// UI-facing state for one tab. Owns the tab's <see cref="IBrowserView"/>
/// (engine abstraction — never a raw WebView2) and mirrors its navigation
/// snapshot into bindable properties.
/// </summary>
public sealed class TabViewModel : ObservableObject, IDisposable
{
    private bool _isActive;
    private string _title = "新标签页";
    private string _url = string.Empty;
    private bool _isLoading;
    private bool _canGoBack;
    private bool _canGoForward;
    private bool _isNewTab = true;
    private Visibility _contentVisibility = Visibility.Collapsed;

    public TabViewModel(IBrowserView view, bool restored = false)
    {
        View = view;
        IsRestored = restored;
        view.StateChanged += OnStateChanged;
        view.NewTabSearch += OnNewTabSearch;
    }

    public IBrowserView View { get; }

    /// <summary>Stable id matching the engine view, used by session snapshots.</summary>
    public string Id => (View as WebView2BrowserView)?.Id ?? Guid.NewGuid().ToString("N");

    public bool IsRestored { get; }

    /// <summary>Raised when the new-tab page's own search box submits text.</summary>
    public event EventHandler<string>? NewTabSearchRequested;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (SetField(ref _isActive, value))
            {
                ContentVisibility = value ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    public Visibility ContentVisibility
    {
        get => _contentVisibility;
        private set => SetField(ref _contentVisibility, value);
    }

    public string Title
    {
        get => _title;
        private set => SetField(ref _title, value);
    }

    public string Url
    {
        get => _url;
        private set => SetField(ref _url, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetField(ref _isLoading, value);
    }

    public bool CanGoBack
    {
        get => _canGoBack;
        private set => SetField(ref _canGoBack, value);
    }

    public bool CanGoForward
    {
        get => _canGoForward;
        private set => SetField(ref _canGoForward, value);
    }

    public bool IsNewTab
    {
        get => _isNewTab;
        private set => SetField(ref _isNewTab, value);
    }

    /// <summary>Short label used when the tab strip is narrow.</summary>
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "新标签页" : Title;

    public ImageSource? Favicon => null; // Favicons arrive in M2 (network stack).

    private void OnStateChanged(object? sender, NavigationSnapshot s)
    {
        var isNewTab = string.IsNullOrEmpty(s.Url) ||
                       s.Url.Contains(WebView2BrowserView.NewTabVirtualHost, StringComparison.OrdinalIgnoreCase);

        IsNewTab = isNewTab;
        Url = isNewTab ? string.Empty : s.Url;
        Title = isNewTab || string.IsNullOrWhiteSpace(s.Title) ? "新标签页" : s.Title;
        IsLoading = s.IsLoading;
        CanGoBack = s.CanGoBack;
        CanGoForward = s.CanGoForward;
        OnPropertyChanged(nameof(DisplayTitle));
    }

    private void OnNewTabSearch(object? sender, string text) =>
        NewTabSearchRequested?.Invoke(this, text);

    public void Dispose()
    {
        View.StateChanged -= OnStateChanged;
        View.NewTabSearch -= OnNewTabSearch;
        View.Dispose();
    }
}
