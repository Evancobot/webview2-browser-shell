using Microsoft.Web.WebView2.Core;

namespace ChromeClone.Engine;

/// <summary>
/// Provides a shared <see cref="CoreWebView2Environment"/>. All browser views
/// in the process use one environment + one user-data folder so cookies, cache
/// and storage are shared across tabs while each tab still gets its own
/// WebView2/controller.
/// </summary>
public interface IWebView2EnvironmentFactory
{
    Task<CoreWebView2Environment> GetOrCreateAsync();
}
