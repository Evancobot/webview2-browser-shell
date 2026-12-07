namespace ChromeClone.Core.Omnibox;

/// <summary>
/// 建议列表的纯 C# 键盘状态机：只管选中索引与列表内容，不引用任何 WPF 类型。
/// 上下移动钳制在边界内（不循环）；Delete 删除当前项并修正索引；
/// Tab 给出补全文本；Commit 返回当前选中项。
/// </summary>
public sealed class SuggestionSelection
{
    private readonly List<OmniboxSuggestion> _items;
    private int _selectedIndex = -1;

    public SuggestionSelection(IEnumerable<OmniboxSuggestion>? items = null)
    {
        _items = items is null
            ? new List<OmniboxSuggestion>()
            : new List<OmniboxSuggestion>(items);
    }

    public IReadOnlyList<OmniboxSuggestion> Items => _items;

    /// <summary>当前选中索引；无选中（输入原文回车）时为 -1。</summary>
    public int SelectedIndex => _selectedIndex;

    public OmniboxSuggestion? Selected =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

    /// <summary>用新一轮查询结果替换列表并重置选中状态。</summary>
    public void Replace(IEnumerable<OmniboxSuggestion> items)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = -1;
    }

    /// <summary>
    /// 列表被新一轮结果替换后，按目标 URL 还原用户此前已建立的键盘选中，
    /// 避免异步（在线联想）结果晚到把选中重置为 -1。命中返回 true，未命中保持无选中。
    /// </summary>
    public bool RestoreSelectionByUrl(string? destinationUrl)
    {
        if (string.IsNullOrEmpty(destinationUrl))
        {
            return false;
        }

        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].DestinationUrl, destinationUrl, System.StringComparison.Ordinal))
            {
                _selectedIndex = i;
                return true;
            }
        }

        return false;
    }

    /// <summary>下移一项，到末尾钳制（不循环回开头）。返回是否发生移动。</summary>
    public bool MoveNext()
    {
        if (_items.Count == 0 || _selectedIndex >= _items.Count - 1)
        {
            return false;
        }

        _selectedIndex++;
        return true;
    }

    /// <summary>上移一项，到顶部钳制为 -1（回到输入原文），不循环。</summary>
    public bool MovePrevious()
    {
        if (_selectedIndex < 0)
        {
            return false;
        }

        _selectedIndex--;
        return true;
    }

    /// <summary>
    /// 删除当前选中项。仅 <see cref="OmniboxSuggestion.CanDelete"/> 为真时删除，
    /// 返回被删除的建议；无选中或不可删时返回 null。
    /// </summary>
    public OmniboxSuggestion? TryDeleteAt()
    {
        var selected = Selected;
        if (selected is null || !selected.CanDelete)
        {
            return null;
        }

        var removedIndex = _selectedIndex;
        _items.RemoveAt(removedIndex);

        // 删除后钳制索引：列表变短或已到末尾时停在新的最后一项。
        if (_selectedIndex >= _items.Count)
        {
            _selectedIndex = _items.Count - 1;
        }

        return selected;
    }

    /// <summary>Tab 补全：返回当前选中项的 FillIntoEdit；无选中返回 null。</summary>
    public string? GetTabCompletion() => Selected?.FillIntoEdit;

    /// <summary>回车提交：有选中返回选中项，否则返回 null（调用方按输入原文分类导航）。</summary>
    public OmniboxSuggestion? Commit() => Selected;
}
