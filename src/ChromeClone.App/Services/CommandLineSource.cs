using ChromeClone.Core.Preferences;

namespace ChromeClone.App.Services;

/// <summary>
/// 命令行层适配：把 <c>--&lt;dotted-key&gt;=&lt;value&gt;</c> 启动参数映射到偏好键，
/// 也支持无值布尔开关 <c>--privacy.telemetry_enabled</c>（等同 true）。
/// 未知键、只读键与无法识别的参数一律忽略；值原样作为原始文本交给
/// <see cref="PreferenceService"/> 做类型/白名单校验，非法值会被逐层回退。
/// </summary>
public sealed class CommandLineSource : ICommandLineSource
{
    private readonly IReadOnlyDictionary<string, string> _rawValues;

    public CommandLineSource(IEnumerable<string>? args = null)
    {
        var tokens = args ?? Environment.GetCommandLineArgs().Skip(1);
        _rawValues = Parse(tokens);
    }

    public bool TryGetRaw(string key, out string raw) => _rawValues.TryGetValue(key, out raw!);

    private static Dictionary<string, string> Parse(IEnumerable<string> args)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var token in args)
        {
            if (string.IsNullOrWhiteSpace(token) || !token.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var body = token[2..];
            var separator = body.IndexOf('=');
            var key = separator >= 0 ? body[..separator] : body;
            var value = separator >= 0 ? body[(separator + 1)..] : null;

            if (!PreferenceCatalog.IsKnown(key) || !PreferenceCatalog.Require(key).IsWritable)
            {
                continue;
            }

            var meta = PreferenceCatalog.Require(key);
            if (value is null)
            {
                // 无值参数仅对布尔键有意义，视为开启。
                if (meta.ValueType == typeof(bool))
                {
                    result[key] = "true";
                }

                continue;
            }

            // 字符串/枚举值序列化为 JSON 文本（加引号）；数字与布尔保持裸 JSON 字面量。
            if (meta.ValueType == typeof(string))
            {
                result[key] = System.Text.Json.JsonSerializer.Serialize(value);
            }
            else if (meta.ValueType == typeof(string[]))
            {
                // 命令行多值用分号分隔，如 --startup.urls="https://a;https://b"。
                var parts = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                result[key] = System.Text.Json.JsonSerializer.Serialize(parts);
            }
            else
            {
                result[key] = value;
            }
        }

        return result;
    }
}
