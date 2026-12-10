using System.IO;
using System.Security;
using ChromeClone.Core.Preferences;
using Microsoft.Win32;

namespace ChromeClone.App.Services;

/// <summary>
/// 策略层的注册表适配：读取 HKLM\SOFTWARE\Policies\ChromeClone 下的键值，
/// 键名与偏好键同名（点分）。仅采集 <see cref="PreferenceCatalog"/> 中已知的可写键，
/// 注册表中的未知键忽略。Microsoft.Win32 仅出现在 App 层，Core 保持零平台依赖。
/// 构造允许注入根 RegistryKey（如 HKCU 下的临时键），便于无管理员权限的演示与验证。
/// </summary>
public sealed class RegistryPolicySource : IPolicySource, IDisposable
{
    public const string DefaultPolicySubKey = @"SOFTWARE\Policies\ChromeClone";

    private readonly RegistryKey? _root;
    private readonly bool _ownsRoot;
    private readonly IReadOnlyDictionary<string, string> _rawValues;

    public RegistryPolicySource()
        : this(OpenDefaultRoot(), ownsRoot: true)
    {
    }

    public RegistryPolicySource(RegistryKey? root, bool ownsRoot = false)
    {
        _root = root;
        _ownsRoot = ownsRoot;
        _rawValues = LoadValues(root);
        ManagedKeys = _rawValues.Keys.ToArray();
    }

    public IReadOnlyCollection<string> ManagedKeys { get; }

    public bool TryGetRaw(string key, out string raw) => _rawValues.TryGetValue(key, out raw!);

    public void Dispose()
    {
        if (_ownsRoot)
        {
            _root?.Dispose();
        }
    }

    private static RegistryKey? OpenDefaultRoot()
    {
        try
        {
            // 64 位视图读取 HKLM 策略键；键不存在时返回 null，等同于“无策略”。
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            return baseKey.OpenSubKey(DefaultPolicySubKey, writable: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    private static Dictionary<string, string> LoadValues(RegistryKey? root)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root is null)
        {
            return result;
        }

        foreach (var valueName in root.GetValueNames())
        {
            if (!PreferenceCatalog.IsKnown(valueName))
            {
                continue;
            }

            var meta = PreferenceCatalog.Require(valueName);
            if (!meta.IsWritable)
            {
                continue;
            }

            var value = root.GetValue(valueName);
            if (TryToRawJson(value, meta, out var raw))
            {
                result[valueName] = raw;
            }
        }

        return result;
    }

    private static bool TryToRawJson(object? value, PreferenceKey meta, out string raw)
    {
        raw = string.Empty;
        if (value is null)
        {
            return false;
        }

        try
        {
            if (meta.ValueType == typeof(bool))
            {
                // 注册表常用 DWORD(0/1) 或字符串 "true"/"false" 表达布尔。
                var flag = value switch
                {
                    int i => i != 0,
                    long l => l != 0,
                    string s when bool.TryParse(s, out var b) => b,
                    _ => false,
                };
                raw = flag ? "true" : "false";
                return true;
            }

            if (meta.ValueType == typeof(int))
            {
                var number = Convert.ToInt32(value);
                raw = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return true;
            }

            if (meta.ValueType == typeof(string))
            {
                raw = System.Text.Json.JsonSerializer.Serialize(value.ToString());
                return true;
            }

            if (meta.ValueType == typeof(string[]) && value is string[] array)
            {
                raw = System.Text.Json.JsonSerializer.Serialize(array);
                return true;
            }
        }
        catch (FormatException)
        {
            return false;
        }
        catch (InvalidCastException)
        {
            return false;
        }

        return false;
    }
}
