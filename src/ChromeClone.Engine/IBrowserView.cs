using ChromeClone.Core.Navigation;

namespace ChromeClone.Engine;

/// <summary>
/// Engine abstraction implemented by the WebView2 adapter. The UI layer depends
/// only on this interface, never on WebView2 directly, so the engine can later
/// be swapped for CEF or a self-built Chromium without touching UI code
/// (plan §4.1 iron rule).
/// </summary>
public interface IBrowserView : IDisposable
{
    /// <summary>The embeddable control to place in the visual tree.</summary>
    System.Windows.FrameworkElement Visual { get; }

    /// <summary>Raised on every navigation/loading state change.</summary>
    event EventHandler<NavigationSnapshot>? StateChanged;

    /// <summary>Raised when the new-tab page asks to run a search (raw text).</summary>
    event EventHandler<string>? NewTabSearch;

    Task EnsureCreatedAsync();

    void Navigate(string url);

    void GoBack();

    void GoForward();

    void Reload();

    void Stop();
}
