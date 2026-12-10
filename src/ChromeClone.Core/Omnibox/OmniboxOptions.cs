namespace ChromeClone.Core.Omnibox;

/// <summary>
/// Omnibox 建议的限流与打分常量。集中放置、命名清晰、带注释，便于调参。
/// 打分权重是独立常量，禁止直接拿 PageTransition 枚举数值当权重。
/// </summary>
public sealed record OmniboxOptions
{
    // —— 分组限流（组内先截断，合并后再做总数截断）——
    public int MaxShortcuts { get; init; } = 4;
    public int MaxHistory { get; init; } = 5;
    public int MaxBookmarks { get; init; } = 3;
    public int MaxSearch { get; init; } = 5;
    public int MaxTotal { get; init; } = 10;

    /// <summary>空输入聚焦地址栏时返回的 Top 站点数。</summary>
    public int EmptyInputTopSites { get; init; } = 8;

    // —— 匹配分（取字段/模式组合中的最高一项，不叠加）——
    public double HostPrefixScore { get; init; } = 600;
    public double HostContainsScore { get; init; } = 250;
    public double UrlPrefixScore { get; init; } = 450;
    public double UrlContainsScore { get; init; } = 180;
    public double TitlePrefixScore { get; init; } = 350;
    public double TitleContainsScore { get; init; } = 120;

    // —— 频次权重（log 衰减，避免高频项无上限碾压）——
    // 访问权重须高于新鲜度量级：保证「同站点访问 ≥3 次」的频次优势不会被
    // 竞争项仅因更新一点的时间戳反超（DoD#2 的确定性排序前提）。
    public double HistoryVisitWeight { get; init; } = 200;
    public double HistoryTypedWeight { get; init; } = 80;
    public double ShortcutHitsWeight { get; init; } = 150;

    // —— 新鲜度：100 * exp(-ageDays / 14)，14 天时间常数，作为次级排序信号 ——
    public double FreshnessScale { get; init; } = 100;
    public double FreshnessHalfLifeDays { get; init; } = 14;

    // —— 组基值 ——
    // 捷径是用户已学习的输入习惯，同 URL 命中时应优先于普通历史，故基值显著高于历史，
    // 足以覆盖一次普通访问带来的频次差，保证跨组去重时确定性胜出。
    public double ShortcutBaseScore { get; init; } = 220;
    public double HistoryBaseScore { get; init; } = 70;
    public double BookmarkBaseScore { get; init; } = 50;
    public double SearchBaseScore { get; init; } = 30;

    /// <summary>输入恰好等于 host 或完整 URL 时的精确命中加成。</summary>
    public double ExactMatchBonus { get; init; } = 300;

    // —— 来源开关（Tier-1 偏好即时生效）——
    public bool EnableShortcutSuggestions { get; init; } = true;
    public bool EnableHistorySuggestions { get; init; } = true;
    public bool EnableBookmarkSuggestions { get; init; } = true;
    public bool EnableSearchSuggestions { get; init; } = true;

    public static OmniboxOptions Default { get; } = new();
}
