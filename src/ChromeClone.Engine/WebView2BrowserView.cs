using System.IO;
using ChromeClone.Core.Navigation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ChromeClone.Engine;

/// <summary>
/// WebView2 implementation of <see cref="IBrowserView"/>. Each tab owns one
/// instance (its own WebView2/controller) while sharing a process-wide
/// <see cref="CoreWebView2Environment"/> via the injected factory. Owns the
/// WebView2 lifecycle (EnsureCoreWebView2Async is called exactly once), maps
/// the local new-tab page through a virtual host, and translates engine events
/// into <see cref="NavigationSnapshot"/> pushes for the UI.
/// </summary>
public sealed class WebView2BrowserView : IBrowserView
{
    public const string NewTabVirtualHost = "chromeclone.newtab";

    private readonly WebView2 _webView = new();
    private readonly IWebView2EnvironmentFactory _environmentFactory;
    private readonly string _assetFolder;
    private bool _created;
    private bool _disposed;
    private bool _isLoading;
    private bool _lastNavigationSuccess = true;

    public WebView2BrowserView(IWebView2EnvironmentFactory environmentFactory, string assetFolder)
    {
        _environmentFactory = environmentFactory ?? throw new ArgumentNullException(nameof(environmentFactory));
        _assetFolder = assetFolder ?? throw new ArgumentNullException(nameof(assetFolder));
        Id = Guid.NewGuid().ToString("N");
    }

    public string Id { get; }

    public event EventHandler<NavigationSnapshot>? StateChanged;
    public event EventHandler<string>? NewTabSearch;

    public System.Windows.FrameworkElement Visual => _webView;

    public async Task EnsureCreatedAsync()
    {
        if (_created)
        {
            return;
        }

        Directory.CreateDirectory(_assetFolder);

        var environment = await _environmentFactory.GetOrCreateAsync();
        await _webView.EnsureCoreWebView2Async(environment);
        _created = true;

        var core = _webView.CoreWebView2;

        // Serve the local new-tab page over an https virtual host so relative
        // resources and modern web APIs behave normally.
        core.SetVirtualHostNameToFolderMapping(
            NewTabVirtualHost,
            _assetFolder,
            CoreWebView2HostResourceAccessKind.Allow);

        // CoreWebView2 has no public IsLoading flag, so loading state is derived
        // from the top-level navigation lifecycle events.
        core.NavigationStarting += (_, _) =>
        {
            _isLoading = true;
            _lastNavigationSuccess = true;
            PublishState();
        };
        core.NavigationCompleted += (_, e) =>
        {
            _isLoading = false;
            // IsSuccess 反射核实于 WebView2 1.0.2903.40（Boolean 属性，真实存在）。
            _lastNavigationSuccess = e.IsSuccess;
            PublishState();
        };
        core.SourceChanged += (_, _) => PublishState();
        core.HistoryChanged += (_, _) => PublishState();
        core.DocumentTitleChanged += (_, _) => PublishState();

        // New-tab page posts "search:<text>" when its box is submitted.
        core.WebMessageReceived += OnWebMessageReceived;

        NavigateToNewTab();
    }

    public void Navigate(string url)
    {
        if (!_created || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        _lastNavigationSuccess = true;
        _webView.CoreWebView2.Navigate(url);
    }

    public void GoBack()
    {
        if (_created && _webView.CoreWebView2.CanGoBack)
        {
            _webView.CoreWebView2.GoBack();
        }
    }

    public void GoForward()
    {
        if (_created && _webView.CoreWebView2.CanGoForward)
        {
            _webView.CoreWebView2.GoForward();
        }
    }

    public void Reload()
    {
        if (_created)
        {
            _webView.CoreWebView2.Reload();
        }
    }

    public void Stop()
    {
        if (_created)
        {
            try
            {
                _webView.CoreWebView2.Stop();
            }
            catch (InvalidOperationException)
            {
                // No active navigation: nothing to stop.
            }
        }
    }

    public static string NewTabUrl => $"https://{NewTabVirtualHost}/newtab.html";

    public void NavigateToNewTab() => Navigate(NewTabUrl);

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? raw;
        try
        {
            raw = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            return; // Non-string payload (e.g. JSON object) — ignore at M1.
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        const string prefix = "search:";
        if (raw.StartsWith(prefix, StringComparison.Ordinal))
        {
            NewTabSearch?.Invoke(this, raw[prefix.Length..]);
        }
    }

    private void PublishState()
    {
        if (!_created || _disposed)
        {
            return;
        }

        var core = _webView.CoreWebView2;
        var snapshot = new NavigationSnapshot(
            Url: core.Source,
            Title: core.DocumentTitle,
            IsLoading: _isLoading,
            CanGoBack: core.CanGoBack,
            CanGoForward: core.CanGoForward,
            IsSuccess: _lastNavigationSuccess);

        StateChanged?.Invoke(this, snapshot);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _webView.Dispose();
    }
}
