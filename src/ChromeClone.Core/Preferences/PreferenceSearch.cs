namespace ChromeClone.Core.Preferences;

/// <summary>一条设置搜索命中：偏好键元数据 + 所属面板。</summary>
public sealed record PreferenceSearchHit(PreferenceKey Key, PreferencePanel Panel);

/// <summary>
/// 设置搜索（纯函数、零 IO）。在标题、关键词、描述与键名上做大小写不敏感的
/// 子串匹配；中文按子串、英文按键名/词片段匹配。空查询返回全部可展示项，
/// 顺序遵循 <see cref="PreferenceCatalog"/> 的定义顺序，保证结果确定可断言。
/// </summary>
public static class PreferenceSearch
{
    public static IReadOnlyList<PreferenceSearchHit> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return PreferenceCatalog.All
                .Select(key => new PreferenceSearchHit(key, key.Panel))
                .ToArray();
        }

        var term = query.Trim();
        var hits = new List<PreferenceSearchHit>();

        foreach (var key in PreferenceCatalog.All)
        {
            if (Matches(key, term))
            {
                hits.Add(new PreferenceSearchHit(key, key.Panel));
            }
        }

        return hits;
    }

    /// <summary>返回命中键所属的面板集合（保持面板枚举顺序、去重），用于搜索结果分组导航。</summary>
    public static IReadOnlyList<PreferencePanel> SearchPanels(string? query) =>
        Search(query).Select(h => h.Panel).Distinct().ToArray();

    private static bool Matches(PreferenceKey key, string term)
    {
        if (key.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || key.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
            || key.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var keyword in key.Keywords)
        {
            if (keyword.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
