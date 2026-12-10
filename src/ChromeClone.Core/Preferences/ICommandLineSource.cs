namespace ChromeClone.Core.Preferences;

/// <summary>
/// 命令行层（次高优先级，只读）。把 --&lt;dotted-key&gt;=&lt;value&gt; 启动参数
/// 映射到偏好键；未知键/非法值由上层忽略。
/// </summary>
public interface ICommandLineSource
{
    bool TryGetRaw(string key, out string raw);
}
