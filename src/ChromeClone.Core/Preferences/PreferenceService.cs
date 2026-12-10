namespace ChromeClone.Core.Preferences;

/// <summary>偏好值实际生效的来源层，供 UI 标识与测试断言。</summary>
public enum PreferenceSource
{
    Default,
    User,
    CommandLine,
    Policy,
}

/// <summary>偏好变更事件参数；<see cref="Key"/> 为 null 表示批量变化（如恢复默认）。</summary>
public sealed class PreferenceChangedEventArgs : EventArgs
{
    public PreferenceChangedEventArgs(string? key) => Key = key;

    public string? Key { get; }
}

/// <summary>
/// 四层偏好合并服务（总计划 §4.4）。读取解析顺序固定为
/// 策略 → 命令行 → 用户 → 默认，首个能成功转换的层生效；任一层值损坏即回退下一层，
/// 最终回退默认，故坏数据不会让浏览器崩溃。写入只落用户层，策略受控键拒绝写入。
/// </summary>
public sealed class PreferenceService
{
    private readonly IPolicySource _policy;
    private readonly ICommandLineSource _commandLine;
    private readonly IPreferenceStore _store;

    public PreferenceService(
        IPolicySource policy,
        ICommandLineSource commandLine,
        IPreferenceStore store)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _commandLine = commandLine ?? throw new ArgumentNullException(nameof(commandLine));
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>用户偏好发生变化时触发；Key 为 null 表示全量变化（恢复默认）。</summary>
    public event EventHandler<PreferenceChangedEventArgs>? Changed;

    /// <summary>该键是否被企业策略锁定（UI 应置灰且禁止写入）。</summary>
    public bool IsManaged(string key) => _policy.ManagedKeys.Contains(key);

    public T Get<T>(string key)
    {
        var meta = PreferenceCatalog.Require(key);

        // 只读关于项不参与四层覆盖，直接返回默认（运行期展示值由 UI 层另行填充）。
        if (!meta.IsWritable)
        {
            return PreferenceValue.Convert<T>(meta.DefaultValue, meta);
        }

        if (_policy.TryGetRaw(key, out var raw) && TryConvertText<T>(raw, meta, out var v))
        {
            return v;
        }

        if (_commandLine.TryGetRaw(key, out raw) && TryConvertText<T>(raw, meta, out v))
        {
            return v;
        }

        if (_store.TryGet(key, out var stored) && TryConvert<T>(stored, meta, out v))
        {
            return v;
        }

        return PreferenceValue.Convert<T>(meta.DefaultValue, meta);
    }

    /// <summary>非泛型读取，返回目标类型的装箱值，供数据绑定等无编译期类型场景使用。</summary>
    public object? GetValue(string key)
    {
        var meta = PreferenceCatalog.Require(key);
        if (!meta.IsWritable)
        {
            return PreferenceValue.Convert(meta.DefaultValue, meta.ValueType, meta);
        }

        if (_policy.TryGetRaw(key, out var raw) && TryConvertText(raw, meta.ValueType, meta, out var v))
        {
            return v;
        }

        if (_commandLine.TryGetRaw(key, out raw) && TryConvertText(raw, meta.ValueType, meta, out v))
        {
            return v;
        }

        if (_store.TryGet(key, out var stored) && TryConvert(stored, meta.ValueType, meta, out v))
        {
            return v;
        }

        return PreferenceValue.Convert(meta.DefaultValue, meta.ValueType, meta);
    }

    /// <summary>诊断当前键的生效来源（按四层链逐级探测）。</summary>
    public PreferenceSource GetSource(string key)
    {
        var meta = PreferenceCatalog.Require(key);
        if (!meta.IsWritable)
        {
            return PreferenceSource.Default;
        }

        if (_policy.TryGetRaw(key, out var raw) && TryConvertText(raw, meta.ValueType, meta, out _))
        {
            return PreferenceSource.Policy;
        }

        if (_commandLine.TryGetRaw(key, out raw) && TryConvertText(raw, meta.ValueType, meta, out _))
        {
            return PreferenceSource.CommandLine;
        }

        if (_store.TryGet(key, out var stored) && TryConvert(stored, meta.ValueType, meta, out _))
        {
            return PreferenceSource.User;
        }

        return PreferenceSource.Default;
    }

    /// <summary>
    /// 写入用户层。只读键或策略受控键拒绝；值经白名单/类型校验。
    /// 写入值等于默认值时移除用户层键，让默认自然生效。
    /// </summary>
    public void Set<T>(string key, T value)
    {
        var meta = PreferenceCatalog.Require(key);
        if (!meta.IsWritable)
        {
            throw new InvalidOperationException($"偏好键 {key} 为只读项，不可写入。");
        }

        if (IsManaged(key))
        {
            throw new InvalidOperationException($"偏好键 {key} 被企业策略锁定，不可修改。");
        }

        var validated = PreferenceValue.Convert<T>(value, meta);

        if (IsDefaultValue(meta, validated))
        {
            _store.Remove(key);
        }
        else
        {
            _store.Set(key, validated);
        }

        Changed?.Invoke(this, new PreferenceChangedEventArgs(key));
    }

    /// <summary>恢复默认：仅清空用户层，不触碰书签/历史等其它数据。</summary>
    public void ResetToDefaults()
    {
        _store.Clear();
        Changed?.Invoke(this, new PreferenceChangedEventArgs(null));
    }

    private static bool TryConvertText<T>(string raw, PreferenceKey meta, out T value)
    {
        try
        {
            value = PreferenceValue.Convert<T>(raw, meta);
            return true;
        }
        catch (PreferenceValueException)
        {
            value = default!;
            return false;
        }
    }

    private static bool TryConvertText(string raw, Type type, PreferenceKey meta, out object? value)
    {
        try
        {
            value = PreferenceValue.Convert(raw, type, meta);
            return true;
        }
        catch (PreferenceValueException)
        {
            value = null;
            return false;
        }
    }

    private static bool TryConvert<T>(object? raw, PreferenceKey meta, out T value)
    {
        try
        {
            value = PreferenceValue.Convert<T>(raw, meta);
            return true;
        }
        catch (PreferenceValueException)
        {
            value = default!;
            return false;
        }
    }

    private static bool TryConvert(object? raw, Type type, PreferenceKey meta, out object? value)
    {
        try
        {
            value = PreferenceValue.Convert(raw, type, meta);
            return true;
        }
        catch (PreferenceValueException)
        {
            value = null;
            return false;
        }
    }

    private static bool IsDefaultValue(PreferenceKey meta, object? value)
    {
        if (meta.ValueType == typeof(string[]))
        {
            var current = (string[]?)value ?? Array.Empty<string>();
            var @default = (string[]?)meta.DefaultValue ?? Array.Empty<string>();
            return current.SequenceEqual(@default);
        }

        return Equals(value, meta.DefaultValue);
    }
}
