namespace ChromeClone.Core.Preferences;

/// <summary>
/// 单个偏好键的强类型元数据。键名采用小写下划线点分（与 Chromium 风格一致，
/// 可直接映射注册表策略键名与 --key=value 命令行参数）。
/// </summary>
public sealed class PreferenceKey
{
    public required string Name { get; init; }

    /// <summary>偏好值的托管类型（bool / int / string / string[]）。枚举以小写字符串存储。</summary>
    public required Type ValueType { get; init; }

    /// <summary>默认值，类型必须与 <see cref="ValueType"/> 一致。</summary>
    public required object DefaultValue { get; init; }

    public required PreferencePanel Panel { get; init; }

    /// <summary>UI 显示标题（中文）。</summary>
    public required string Title { get; init; }

    /// <summary>用于设置搜索的关键词（含中文词与英文 token）。</summary>
    public required IReadOnlyList<string> Keywords { get; init; }

    /// <summary>一句话说明，供设置搜索与面板副标题使用。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>false = 只读关于项，不写入用户层、不可被策略/命令行覆盖。</summary>
    public bool IsWritable { get; init; } = true;

    /// <summary>Tier-1 本期真实即时生效；Tier-2 仅持久化/覆盖/置灰，运行行为留待后续里程碑。</summary>
    public bool IsTierOne { get; init; }

    /// <summary>枚举/整型允许的合法取值；null 表示不做白名单校验。</summary>
    public IReadOnlySet<string>? AllowedValues { get; init; }
}
