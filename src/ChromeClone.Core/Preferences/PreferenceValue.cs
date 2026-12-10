using System.Text.Json;

namespace ChromeClone.Core.Preferences;

/// <summary>
/// 偏好值的统一转换与校验。所有来源（策略/命令行的原始 JSON 文本、用户存储对象、
/// 默认值）最终都经此转换为目标托管类型；转换失败或越界统一抛
/// <see cref="PreferenceValueException"/>，由 <see cref="PreferenceService"/> 回退下一层。
/// </summary>
public static class PreferenceValue
{
    public static T Convert<T>(object? raw, PreferenceKey meta)
    {
        var value = ConvertCore(raw, typeof(T), meta);
        return value is T typed ? typed : (T)DefaultOf(typeof(T));
    }

    public static object? Convert(object? raw, Type targetType, PreferenceKey meta) =>
        ConvertCore(raw, targetType, meta);

    private static object? ConvertCore(object? raw, Type targetType, PreferenceKey meta)
    {
        if (raw is null)
        {
            throw new PreferenceValueException(meta.Name, "值为 null");
        }

        // 原始 JSON 文本（策略/命令行来源）先解析为 JsonElement。
        if (raw is string rawText && LooksLikeJson(rawText, targetType))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawText);
                return FromJson(doc.RootElement, targetType, meta);
            }
            catch (JsonException ex)
            {
                throw new PreferenceValueException(meta.Name, $"非法 JSON：{ex.Message}");
            }
        }

        if (raw is JsonElement element)
        {
            return FromJson(element, targetType, meta);
        }

        if (targetType == typeof(bool))
        {
            return raw switch
            {
                bool b => b,
                int i => i != 0,
                long l => l != 0,
                string s when bool.TryParse(s, out var b) => b,
                _ => throw Bad(meta, raw),
            };
        }

        if (targetType == typeof(int))
        {
            return raw switch
            {
                int i => i,
                long l => checked((int)l),
                double d => checked((int)d),
                string s when int.TryParse(s, out var i) => i,
                _ => throw Bad(meta, raw),
            };
        }

        if (targetType == typeof(string))
        {
            var s = raw as string ?? raw.ToString();
            return ValidateEnum(meta, s!);
        }

        if (targetType == typeof(string[]))
        {
            return raw switch
            {
                string[] arr => arr,
                IEnumerable<string> e => e.ToArray(),
                IEnumerable<object?> e => e.Select(x => x?.ToString() ?? string.Empty).ToArray(),
                _ => throw Bad(meta, raw),
            };
        }

        throw new PreferenceValueException(meta.Name, $"不支持的目标类型 {targetType.Name}");
    }

    private static object FromJson(JsonElement element, Type targetType, PreferenceKey meta)
    {
        if (targetType == typeof(bool))
        {
            return element.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => element.GetInt32() != 0,
                _ => throw Bad(meta, element.ToString()),
            };
        }

        if (targetType == typeof(int))
        {
            return element.ValueKind == JsonValueKind.Number
                ? element.GetInt32()
                : throw Bad(meta, element.ToString());
        }

        if (targetType == typeof(string))
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                throw Bad(meta, element.ToString());
            }

            return ValidateEnum(meta, element.GetString() ?? string.Empty);
        }

        if (targetType == typeof(string[]))
        {
            if (element.ValueKind != JsonValueKind.Array)
            {
                throw Bad(meta, element.ToString());
            }

            return element.EnumerateArray()
                .Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? string.Empty : x.ToString())
                .ToArray();
        }

        throw new PreferenceValueException(meta.Name, $"不支持的目标类型 {targetType.Name}");
    }

    /// <summary>枚举型字符串（声明了 AllowedValues）必须命中白名单，否则视为越界回退。</summary>
    private static string ValidateEnum(PreferenceKey meta, string value)
    {
        if (meta.AllowedValues is not null && !meta.AllowedValues.Contains(value))
        {
            throw new PreferenceValueException(
                meta.Name, $"值 \"{value}\" 不在允许集合 [{string.Join(", ", meta.AllowedValues)}] 内");
        }

        return value;
    }

    /// <summary>
    /// 仅当目标不是普通字符串、或文本本身是 JSON 字面量/数组时才按 JSON 解析；
    /// 普通字符串（如主页 URL、下载目录）按原样返回，避免被误判。
    /// </summary>
    private static bool LooksLikeJson(string text, Type targetType)
    {
        if (targetType == typeof(string[]))
        {
            return true; // 数组只能经 JSON 表达
        }

        var t = text.AsSpan().TrimStart();
        return t.StartsWith("\"") || t.StartsWith("[") || t.StartsWith("{")
            || t.Equals("true", StringComparison.OrdinalIgnoreCase)
            || t.Equals("false", StringComparison.OrdinalIgnoreCase)
            || (t.Length > 0 && char.IsDigit(t[0]));
    }

    private static object DefaultOf(Type type) =>
        type.IsValueType ? Activator.CreateInstance(type)! : null!;

    private static PreferenceValueException Bad(PreferenceKey meta, object? raw) =>
        new(meta.Name, $"无法把值 \"{raw}\" 转换为 {meta.ValueType.Name}");
}

/// <summary>偏好值缺失、类型不符或越界时抛出，触发四层链的逐层回退。</summary>
public sealed class PreferenceValueException : Exception
{
    public PreferenceValueException(string key, string reason)
        : base($"偏好键 {key} 的值无效：{reason}")
    {
    }
}
