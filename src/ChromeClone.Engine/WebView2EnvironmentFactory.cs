using System.IO;
using Microsoft.Web.WebView2.Core;

namespace ChromeClone.Engine;

/// <summary>
/// Lazily creates and caches a single <see cref="CoreWebView2Environment"/>
/// for the whole process. Creation happens at most once even under concurrent
/// first-tab requests.
/// </summary>
public sealed class WebView2EnvironmentFactory : IWebView2EnvironmentFactory
{
    private readonly string _userDataFolder;
    private Task<CoreWebView2Environment>? _environmentTask;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WebView2EnvironmentFactory(string userDataFolder)
    {
        _userDataFolder = userDataFolder ?? throw new ArgumentNullException(nameof(userDataFolder));
    }

    public async Task<CoreWebView2Environment> GetOrCreateAsync()
    {
        if (_environmentTask is { IsCompletedSuccessfully: true } cached)
        {
            return cached.Result;
        }

        await _gate.WaitAsync();
        try
        {
            _environmentTask ??= CreateAsync();
            return await _environmentTask;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CoreWebView2Environment> CreateAsync()
    {
        Directory.CreateDirectory(_userDataFolder);
        return await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: _userDataFolder);
    }
}
