using ChromeClone.Core.Omnibox;
using Xunit;

namespace ChromeClone.Core.Tests;

public class SuggestionSelectionTests
{
    private static OmniboxSuggestion Suggestion(bool canDelete = true, string url = "https://example.com/")
        => new()
        {
            Type = SuggestionType.History,
            Match = MatchMode.Prefix,
            DisplayText = url,
            Description = url,
            DestinationUrl = url,
            FillIntoEdit = url,
            Score = 100,
            CanDelete = canDelete,
            IsBookmarked = false,
        };

    [Fact]
    public void EmptyList_MovementIsClampedAndCommitReturnsNull()
    {
        var sut = new SuggestionSelection();

        Assert.Equal(-1, sut.SelectedIndex);
        Assert.False(sut.MoveNext());
        Assert.False(sut.MovePrevious());
        Assert.Null(sut.Commit());
        Assert.Null(sut.GetTabCompletion());
    }

    [Fact]
    public void MoveNext_ClampsAtEndWithoutWrapping()
    {
        var sut = new SuggestionSelection(new[] { Suggestion(), Suggestion() });

        Assert.True(sut.MoveNext());
        Assert.Equal(0, sut.SelectedIndex);
        Assert.True(sut.MoveNext());
        Assert.Equal(1, sut.SelectedIndex);
        Assert.False(sut.MoveNext()); // 到末尾钳制，不循环
        Assert.Equal(1, sut.SelectedIndex);
    }

    [Fact]
    public void MovePrevious_ClampsToMinusOneWithoutWrapping()
    {
        var sut = new SuggestionSelection(new[] { Suggestion(), Suggestion() });
        sut.MoveNext();
        sut.MoveNext();

        Assert.True(sut.MovePrevious());
        Assert.Equal(0, sut.SelectedIndex);
        Assert.True(sut.MovePrevious());
        Assert.Equal(-1, sut.SelectedIndex);
        Assert.False(sut.MovePrevious()); // 顶部钳制，不循环
    }

    [Fact]
    public void Commit_WithoutSelection_ReturnsNull()
    {
        var sut = new SuggestionSelection(new[] { Suggestion() });

        Assert.Null(sut.Commit());

        sut.MoveNext();
        Assert.NotNull(sut.Commit());
    }

    [Fact]
    public void TabCompletion_ReturnsSelectedFillIntoEdit()
    {
        var sut = new SuggestionSelection(new[]
        {
            Suggestion(url: "https://example.com/"),
        });

        Assert.Null(sut.GetTabCompletion());
        sut.MoveNext();
        Assert.Equal("https://example.com/", sut.GetTabCompletion());
    }

    [Fact]
    public void TryDeleteAt_DeletableItem_RemovesAndClampsIndex()
    {
        var first = Suggestion(url: "https://a.example.com/");
        var second = Suggestion(url: "https://b.example.com/");
        var third = Suggestion(url: "https://c.example.com/");
        var sut = new SuggestionSelection(new[] { first, second, third });
        sut.MoveNext();
        sut.MoveNext();
        Assert.Equal(1, sut.SelectedIndex);

        var deleted = sut.TryDeleteAt();

        Assert.NotNull(deleted);
        Assert.Equal("https://b.example.com/", deleted!.DestinationUrl);
        Assert.Equal(2, sut.Items.Count);
        Assert.Equal(1, sut.SelectedIndex); // 索引仍指向删除位置（现即最后一项）
    }

    [Fact]
    public void TryDeleteAt_LastItem_ClampsToNewLastIndex()
    {
        var sut = new SuggestionSelection(new[] { Suggestion(), Suggestion() });
        sut.MoveNext();
        sut.MoveNext();
        Assert.Equal(1, sut.SelectedIndex);

        sut.TryDeleteAt();

        Assert.Single(sut.Items);
        Assert.Equal(0, sut.SelectedIndex);
    }

    [Fact]
    public void TryDeleteAt_NonDeletableItem_ReturnsNullAndKeepsItem()
    {
        var sut = new SuggestionSelection(new[]
        {
            Suggestion(canDelete: false, url: "https://bookmark.example.com/"),
        });
        sut.MoveNext();

        var deleted = sut.TryDeleteAt();

        Assert.Null(deleted);
        Assert.Single(sut.Items);
        Assert.Equal(0, sut.SelectedIndex);
    }

    [Fact]
    public void TryDeleteAt_WithoutSelection_ReturnsNull()
    {
        var sut = new SuggestionSelection(new[] { Suggestion() });

        Assert.Null(sut.TryDeleteAt());
        Assert.Single(sut.Items);
    }

    [Fact]
    public void Replace_ResetsSelectionAndItems()
    {
        var sut = new SuggestionSelection(new[] { Suggestion(), Suggestion() });
        sut.MoveNext();

        sut.Replace(new[] { Suggestion(url: "https://replaced.example.com/") });

        Assert.Single(sut.Items);
        Assert.Equal(-1, sut.SelectedIndex);
        Assert.Equal("https://replaced.example.com/", sut.Items[0].DestinationUrl);
    }

    [Fact]
    public void RestoreSelectionByUrl_AfterReplace_RestoresSameDestinationSelection()
    {
        var first = Suggestion(url: "https://a.example.com/");
        var second = Suggestion(url: "https://b.example.com/");
        var sut = new SuggestionSelection(new[] { first, second });
        sut.MoveNext(); // 选中 first
        Assert.Equal("https://a.example.com/", sut.Selected!.DestinationUrl);

        // 模拟异步结果晚到：替换为含同一目标 URL 的新列表（顺序可能变化）。
        var refreshedSecond = Suggestion(url: "https://b.example.com/");
        var refreshedFirst = Suggestion(url: "https://a.example.com/");
        sut.Replace(new[] { refreshedSecond, refreshedFirst });
        Assert.Equal(-1, sut.SelectedIndex);

        var restored = sut.RestoreSelectionByUrl("https://a.example.com/");

        Assert.True(restored);
        Assert.Equal(1, sut.SelectedIndex);
        Assert.Equal("https://a.example.com/", sut.Selected!.DestinationUrl);
    }

    [Fact]
    public void RestoreSelectionByUrl_WhenUrlMissing_KeepsNoSelection()
    {
        var sut = new SuggestionSelection(new[] { Suggestion(url: "https://a.example.com/") });
        sut.MoveNext();

        sut.Replace(new[] { Suggestion(url: "https://other.example.com/") });
        var restored = sut.RestoreSelectionByUrl("https://a.example.com/");

        Assert.False(restored);
        Assert.Equal(-1, sut.SelectedIndex);
        Assert.Null(sut.Selected);
    }

    [Fact]
    public void RestoreSelectionByUrl_NullOrEmpty_ReturnsFalseAndKeepsNoSelection()
    {
        var sut = new SuggestionSelection(new[] { Suggestion() });
        sut.Replace(new[] { Suggestion() });

        Assert.False(sut.RestoreSelectionByUrl(null));
        Assert.False(sut.RestoreSelectionByUrl(string.Empty));
        Assert.Equal(-1, sut.SelectedIndex);
    }
}
