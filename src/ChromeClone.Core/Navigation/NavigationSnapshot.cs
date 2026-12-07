namespace ChromeClone.Core.Navigation;

/// <summary>
/// Immutable point-in-time state of a browser view, pushed from the engine
/// adapter to the UI whenever navigation state changes.
/// </summary>
public sealed record NavigationSnapshot(
    string Url,
    string Title,
    bool IsLoading,
    bool CanGoBack,
    bool CanGoForward,
    bool IsSuccess = true);
