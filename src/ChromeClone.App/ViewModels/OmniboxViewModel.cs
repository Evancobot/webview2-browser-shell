using System.Collections.ObjectModel;
using System.Threading;
using ChromeClone.Core.Navigation;
using ChromeClone.Core.Omnibox;

namespace ChromeClone.App.ViewModels;

/// <summary>
/// 地址栏建议的 ViewModel：把 Core 的 <see cref="OmniboxService"/> 接到 WPF。
/// 每次输入先同步出本地结果即时渲染，再异步合并在线联想；用 CTS + Query 字符串双保险
/// 丢弃过期响应。键盘选择逻辑全部委托纯 C# 的 <see cref="SuggestionSelection"/>，
/// 因此列表可在不碰鼠标的情况下完整操作（DoD#3）。
/// </summary>
public sealed class OmniboxViewModel : ObservableObject
{
    private readonly OmniboxService _service;
    private readonly SuggestionSelection _selection = new();
    private CancellationTokenSource? _remoteCts;
    private bool _isOpen;
    private string _inputText = string.Empty;

    public OmniboxViewModel(OmniboxService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public ObservableCollection<OmniboxSuggestionItemViewModel> Items { get; } = new();

    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (SetField(ref _isOpen, value))
            {
                OnPropertyChanged(nameof(IsClosed));
            }
        }
    }

    public bool IsClosed => !_isOpen;

    /// <summary>地址栏当前文本（与 TextBox 双向绑定或由 code-behind 同步）。</summary>
    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetField(ref _inputText, value))
            {
                OnInputChanged(value);
            }
        }
    }

    /// <summary>输入变化：本地同步刷新 + 远程异步合并（过期响应靠 query 核对丢弃）。</summary>
    private async void OnInputChanged(string text)
    {
        _remoteCts?.Cancel();
        _remoteCts?.Dispose();
        _remoteCts = null;

        var local = _service.QueryLocal(text);
        ApplyResult(local.Query, local.Suggestions);

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _remoteCts = cts;
        var queryAtRequest = text.Trim();

        OmniboxResult remote;
        try
        {
            remote = await _service.QueryWithRemoteAsync(text, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return; // 已被更新的输入取代
        }

        // 双保险：即便取消令牌漏网，回显 query 与当前输入不一致也直接丢弃。
        if (cts.IsCancellationRequested || remote.Query != queryAtRequest || remote.Query != _inputText.Trim())
        {
            return;
        }

        ApplyResult(remote.Query, remote.Suggestions);
    }

    private void ApplyResult(string query, IReadOnlyList<OmniboxSuggestion> suggestions)
    {
        // 捕获用户在异步（在线联想）结果到达前已建立的键盘选中，刷新后按 URL 还原，
        // 否则远程建议晚到会用 Replace 把选中重置为 -1，导致 Tab 补全/回车选中失效（DoD#3）。
        var selectedUrl = _selection.Selected?.DestinationUrl;

        _selection.Replace(suggestions);
        Items.Clear();
        foreach (var suggestion in suggestions)
        {
            Items.Add(new OmniboxSuggestionItemViewModel(suggestion));
        }

        IsOpen = Items.Count > 0;
        if (selectedUrl is not null && _selection.RestoreSelectionByUrl(selectedUrl))
        {
            SyncSelectionVisual();
        }
        else
        {
            OnPropertyChanged(nameof(SelectedIndex));
        }
    }

    public int SelectedIndex => _selection.SelectedIndex;

    /// <summary>下移（Down）。返回是否应拦截按键。</summary>
    public bool MoveNext()
    {
        if (!IsOpen || Items.Count == 0)
        {
            return false;
        }

        if (_selection.MoveNext())
        {
            SyncSelectionVisual();
        }

        return true;
    }

    /// <summary>上移（Up），到顶部回到输入原文。</summary>
    public bool MovePrevious()
    {
        if (!IsOpen || Items.Count == 0)
        {
            return false;
        }

        if (_selection.MovePrevious())
        {
            SyncSelectionVisual();
        }

        return true;
    }

    private void SyncSelectionVisual()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            Items[i].IsSelected = i == _selection.SelectedIndex;
        }

        OnPropertyChanged(nameof(SelectedIndex));
    }

    /// <summary>Tab 补全：返回要填回地址栏的文本，无选中返回 null。</summary>
    public string? CompleteTab()
    {
        var completion = _selection.GetTabCompletion();
        if (completion is null)
        {
            return null;
        }

        // 补全文本后保持弹窗打开，用户可继续调整或回车。
        _inputText = completion;
        OnPropertyChanged(nameof(InputText));
        return completion;
    }

    /// <summary>
    /// 回车提交。有选中建议则回写捷径/历史并返回其目标；无选中返回 null，
    /// 由调用方按输入原文走 InputClassifier 分类导航。
    /// </summary>
    public OmniboxSuggestion? Commit()
    {
        var selected = _selection.Commit();
        if (selected is not null)
        {
            _service.CommitSelection(selected, _inputText);
        }

        Close();
        return selected;
    }

    /// <summary>原文回车（无选中建议）：交给调用方导航，同时按规则记一条 typed 历史。</summary>
    public void CommitRawNavigation(NavigationRequest request)
    {
        _service.CommitRawText(_inputText, request.Target, title: null);
        Close();
    }

    /// <summary>Delete 键删除当前选中的可删建议（历史/捷径），返回是否处理了按键。</summary>
    public bool TryDeleteSelected()
    {
        if (!IsOpen || _selection.Selected is null || !_selection.Selected.CanDelete)
        {
            return false;
        }

        var removed = _selection.TryDeleteAt();
        if (removed is null)
        {
            return false;
        }

        // 从可观察列表移除同目标项，并同步选中高亮。
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i].DestinationUrl == removed.DestinationUrl)
            {
                Items.RemoveAt(i);
                break;
            }
        }

        SyncSelectionVisual();
        if (Items.Count == 0)
        {
            Close();
        }

        return true;
    }

    public void Close()
    {
        _remoteCts?.Cancel();
        IsOpen = false;
        _selection.Replace(Array.Empty<OmniboxSuggestion>());
        Items.Clear();
        OnPropertyChanged(nameof(SelectedIndex));
    }

    /// <summary>地址栏重新获得焦点且有结果时重新展开。</summary>
    public void ReopenIfHasResults()
    {
        if (Items.Count > 0)
        {
            IsOpen = true;
        }
        else
        {
            OnInputChanged(_inputText);
        }
    }
}
