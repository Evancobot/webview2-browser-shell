namespace ChromeClone.Engine;

/// <summary>
/// Default factory that wires each new tab's view to the shared environment
/// factory and local asset folder (new-tab page).
/// </summary>
public sealed class BrowserViewFactory : IBrowserViewFactory
{
    private readonly IWebView2EnvironmentFactory _environmentFactory;
    private readonly string _assetFolder;

    public BrowserViewFactory(IWebView2EnvironmentFactory environmentFactory, string assetFolder)
    {
        _environmentFactory = environmentFactory ?? throw new ArgumentNullException(nameof(environmentFactory));
        _assetFolder = assetFolder ?? throw new ArgumentNullException(nameof(assetFolder));
    }

    public IBrowserView Create() =>
        new WebView2BrowserView(_environmentFactory, _assetFolder);
}
