namespace ChromeClone.Core.Preferences;

/// <summary>
/// 策略层（最高优先级，只读）。Windows 上由注册表 HKLM\SOFTWARE\Policies\ChromeClone
/// 适配；Core 不依赖 Microsoft.Win32，测试用内存假实现。
/// 原始值统一为该偏好值的 JSON 文本表示（如 true / "bing" / ["a","b"]）。
/// </summary>
public interface IPolicySource
{
    bool TryGetRaw(string key, out string raw);

    /// <summary>当前受控（被策略锁定）的键名集合，用于 UI 置灰。</summary>
    IReadOnlyCollection<string> ManagedKeys { get; }
}
