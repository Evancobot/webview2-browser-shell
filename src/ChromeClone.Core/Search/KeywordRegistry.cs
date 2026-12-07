namespace ChromeClone.Core.Search;

/// <summary>
/// 关键字前缀注册表。仅「触发词 + 空白 + 非空剩余内容」才命中；
/// 裸触发词（如单独的 "b"）不命中，交还普通分类逻辑。
/// </summary>
public sealed class KeywordRegistry
{
    private readonly IReadOnlyDictionary<string, KeywordDefinition> _byTrigger;

    public KeywordRegistry(IEnumerable<KeywordDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var dict = new Dictionary<string, KeywordDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in definitions)
        {
            if (!string.IsNullOrWhiteSpace(def.Trigger))
            {
                dict[def.Trigger.Trim()] = def;
            }
        }

        _byTrigger = dict;
    }

    /// <summary>内置默认：b -> Bing、d -> Baidu（引擎不同，便于测试判别命中）。</summary>
    public static KeywordRegistry CreateDefault() => new(new[]
    {
        new KeywordDefinition("b", SearchEngine.Bing, "Bing 搜索"),
        new KeywordDefinition("d", SearchEngine.Baidu, "百度搜索"),
    });

    /// <summary>
    /// 尝试把输入解析成「关键字 + 查询词」。
    /// 命中条件：trim 后存在空白，首个 token 是已注册触发词，且剩余内容非空白。
    /// </summary>
    public bool TryResolve(string? input, out KeywordDefinition? definition, out string query)
    {
        definition = null;
        query = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        var firstSpace = trimmed.IndexOf(' ');
        if (firstSpace <= 0)
        {
            return false;
        }

        var trigger = trimmed[..firstSpace];
        var remainder = trimmed[(firstSpace + 1)..].Trim();
        if (remainder.Length == 0)
        {
            return false;
        }

        if (!_byTrigger.TryGetValue(trigger, out var def))
        {
            return false;
        }

        definition = def;
        query = remainder;
        return true;
    }
}
