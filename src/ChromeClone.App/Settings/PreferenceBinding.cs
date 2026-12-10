using ChromeClone.Core.Preferences;

namespace ChromeClone.App.Settings;

/// <summary>
/// 单个偏好键的绑定对象：持有元数据 + 当前值引用 + 受控状态，供面板 UserControl 做 Binding。
/// 值变更经 PreferenceService.Set 回写用户层，策略/只读键会被拒绝——Binding 层已做 IsManaged 守卫。
/// </summary>
public sealed class PreferenceBinding
{
    private readonly PreferenceKey _key;
    private readonly PreferenceService _service;

    public PreferenceBinding(PreferenceKey key, PreferenceService service)
    {
        _key = key;
        _service = service;
    }

    public PreferenceKey Key => _key;

    public PreferencePanel Panel => _key.Panel;

    public string Title => _key.Title;

    public string? Description => _key.Description;

    public bool IsTierOne => _key.IsTierOne;

    public bool IsManaged => _service.IsManaged(_key.Name);

    public bool IsReadOnly => !_key.IsWritable;

    public string ManagedLabel => IsManaged ? "由企业策略管理" : string.Empty;

    public IReadOnlySet<string>? AllowedValues => _key.AllowedValues;

    public bool IsBool => _key.ValueType == typeof(bool);
    public bool IsInt => _key.ValueType == typeof(int);
    public bool IsString => _key.ValueType == typeof(string);
    public bool IsStringArray => _key.ValueType == typeof(string[]);
    public bool IsEnum => _key.AllowedValues is not null && _key.AllowedValues.Count > 0;

    /// <summary>当前值（类型化读取，经四层链）。属性化以支持 WPF TwoWay Binding。</summary>
    public object? CurrentValue
    {
        get => _service.GetValue(_key.Name);
        set
        {
            if (IsManaged || IsReadOnly)
            {
                return;
            }

            switch (_key.ValueType.Name)
            {
                case "Boolean":
                    _service.Set<bool>(_key.Name, Convert.ToBoolean(value));
                    break;
                case "Int32":
                    _service.Set<int>(_key.Name, Convert.ToInt32(value));
                    break;
                case "String":
                    _service.Set<string>(_key.Name, value as string ?? string.Empty);
                    break;
                default: // string[]
                    if (value is string[] arr)
                    {
                        _service.Set<string[]>(_key.Name, arr);
                    }
                    else if (value is string joined)
                    {
                        _service.Set<string[]>(_key.Name,
                            joined.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    }
                    break;
            }
        }
    }

    /// <summary>int / string[] 的字符串化展示值（Text Binding 用）。</summary>
    public string DisplayValue
    {
        get
        {
            var v = CurrentValue;
            return v switch
            {
                string[] arr => string.Join(", ", arr),
                null => string.Empty,
                _ => v.ToString() ?? string.Empty,
            };
        }
        set => CurrentValue = value;
    }
}
