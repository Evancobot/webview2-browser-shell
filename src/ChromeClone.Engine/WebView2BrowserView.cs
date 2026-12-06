using System.IO;
using ChromeClone.Core.Navigation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ChromeClone.Engine;

/// <summary>
/// WebView2 implementation of <see cref="IBrowserView"/>. Owns the WebView2
/// lifecycle (EnsureCoreWebView2Async is called exactly once), maps the local
/// new-tab page through a virtual host, and translates engine events into
/// <see cref="NavigationSnapshot"/> pushes for the UI.
/// </summary>
public sealed class WebView2BrowserView : IBrowserView
{
    public const string NewTabVirtualHost = "chromeclone.newtab";

    private readonly WebView2 _webView = new();
    private readonly string _userDataFolder;
    private readonly string _assetFolder;
    private bool _created;
    private bool _disposed;
    private bool _isLoading;

    public WebView2BrowserView(string userDataFolder, string assetFolder)
    {
        _userDataFolder = userDataFolder ?? throw new ArgumentNullException(nameof(userDataFolder));
        _assetFolder = assetFolder ?? throw new ArgumentNullException(nameof(assetFolder));
    }

    public event EventHandler<NavigationSnapshot>? StateChanged;
    public event EventHandler<string>? NewTabSearch;

    public System.Windows.FrameworkElement Visual => _webView;

    public async Task EnsureCreatedAsync()
    {
        if (_created)
        {
            return;
        }

        Directory.CreateDirectory(_userDataFolder);
        Directory.CreateDirectory(_assetFolder);

        var environment = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: _userDataFolder);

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
            PublishState();
        };
        core.NavigationCompleted += (_, _) =>
        {
            _isLoading = false;
            PublishState();
        };
        core.SourceChanged += (_, _) => PublishState();
        core.HistoryChanged += (_, _) => PublishState();
        core.DocumentTitleChanged += (_, _) => PublishState();

        // New-tab page posts { type: "search", text } when its box is submitted.
        core.WebMessageReceived += OnWebMessageReceived;

        NavigateToNewTab();
    }

    public void Navigate(string url)
    {
        if (!_created || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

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
            return; // Non-string payload (e.g. JSON object) — ignore at M0.
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        // Protocol: "search:<raw text>". Keep it deliberately simple for M0.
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
            CanGoForward: core.CanGoForward);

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
