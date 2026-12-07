namespace ChromeClone.Core.Navigation;

/// <summary>
/// 镜像 Chromium content/public/common/page_transition_types.h 的位域模型。
/// 低 8 位 CORE_MASK 存放互斥的核心类型（顺序枚举值 0..10，不是位标志），
/// 高位存放可组合的限定符。打分权重是独立常量，禁止直接拿枚举数值当权重。
/// </summary>
[Flags]
public enum PageTransition : uint
{
    /// <summary>核心类型掩码，取核心类型用 transition &amp; CoreMask。</summary>
    CoreMask = 0xFF,

    // —— 核心类型（互斥，低 8 位顺序值）——
    Typed = 0,
    Link = 1,
    AutoBookmark = 2,
    AutoSubframe = 3,
    ManualSubframe = 4,
    Generated = 5,
    StartPage = 6,
    FormSubmit = 7,
    Reload = 8,
    Keyword = 9,
    KeywordGenerated = 10,

    // —— 限定符（高位，可组合）——
    Blocked = 0x0080_0000,
    ForwardBack = 0x0100_0000,
    FromAddressBar = 0x0200_0000,
    HomePage = 0x0400_0000,
    FromApi = 0x0800_0000,
    ChainStart = 0x2000_0000,
    ChainEnd = 0x4000_0000,
    ClientRedirect = 0x8000_0000,
}

/// <summary>PageTransition 的位域辅助方法。</summary>
public static class PageTransitionExtensions
{
    /// <summary>取出互斥的核心类型（剥除所有限定符）。</summary>
    public static PageTransition CoreType(this PageTransition transition)
        => transition & PageTransition.CoreMask;

    /// <summary>是否带某个限定符（限定符位在核心类型之外的高位）。</summary>
    public static bool HasQualifier(this PageTransition transition, PageTransition qualifier)
        => (transition & qualifier) == qualifier;
}
