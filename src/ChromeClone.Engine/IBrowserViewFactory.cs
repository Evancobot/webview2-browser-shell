namespace ChromeClone.Engine;

/// <summary>
/// Creates independent <see cref="IBrowserView"/> instances (one per tab) that
/// share a single WebView2 environment/user-data folder. The UI depends on this
/// abstraction, never constructing WebView2 objects directly.
/// </summary>
public interface IBrowserViewFactory
{
    IBrowserView Create();
}
