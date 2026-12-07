namespace ChromeClone.Core.Omnibox;

/// <summary>查询词与候选字段的匹配方式（M2 只做前缀/包含，不做模糊匹配）。</summary>
public enum MatchMode
{
    None,
    Prefix,
    Contains,
}
