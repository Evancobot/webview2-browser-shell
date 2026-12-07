using ChromeClone.Core.Omnibox;

namespace ChromeClone.App.ViewModels;

/// <summary>
/// 建议列表里的一行：包装 Core 的不可变 <see cref="OmniboxSuggestion"/>，
/// 仅额外暴露可观察的 IsSelected 供 WPF 高亮，UI 不持有 WebView2。
/// </summary>
public sealed class OmniboxSuggestionItemViewModel : ObservableObject
{
    private bool _isSelected;

    public OmniboxSuggestionItemViewModel(OmniboxSuggestion model)
    {
        Model = model;
    }

    public OmniboxSuggestion Model { get; }

    public SuggestionType Type => Model.Type;

    public string DisplayText => Model.DisplayText;

    public string? Description => Model.Description;

    public string DestinationUrl => Model.DestinationUrl;

    public string FillIntoEdit => Model.FillIntoEdit;

    public bool CanDelete => Model.CanDelete;

    public bool IsBookmarked => Model.IsBookmarked;

    /// <summary>来源分组的中文标签，用于行首类型徽标。</summary>
    public string TypeLabel => Model.Type switch
    {
        SuggestionType.Shortcut => "捷径",
        SuggestionType.History => "历史",
        SuggestionType.Bookmark => "书签",
        SuggestionType.Search => "搜索",
        _ => string.Empty,
    };

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}
