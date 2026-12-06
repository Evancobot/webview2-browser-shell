using ChromeClone.Core.Tabs;
using Xunit;

namespace ChromeClone.Core.Tests;

public class ClosedTabRegistryTests
{
    private static ClosedTabEntry Entry(int n) =>
        new($"title {n}", $"https://example.com/{n}", DateTimeOffset.UtcNow);

    [Fact]
    public void Reopen_EmptyRegistry_ReturnsNull()
    {
        var sut = new ClosedTabRegistry();
        Assert.Null(sut.Reopen());
    }

    [Fact]
    public void Reopen_ReturnsMostRecentlyClosed_Lifo()
    {
        var sut = new ClosedTabRegistry();
        sut.Push(Entry(1));
        sut.Push(Entry(2));
        sut.Push(Entry(3));

        Assert.Equal("https://example.com/3", sut.Reopen()!.Url);
        Assert.Equal("https://example.com/2", sut.Reopen()!.Url);
        Assert.Equal("https://example.com/1", sut.Reopen()!.Url);
        Assert.Null(sut.Reopen());
    }

    [Fact]
    public void Push_BeyondCapacity_EvictsOldestAndKeeps25()
    {
        var sut = new ClosedTabRegistry();
        for (var i = 0; i < 30; i++)
        {
            sut.Push(Entry(i));
        }

        Assert.Equal(ClosedTabRegistry.Capacity, sut.Count);
        Assert.Equal(25, sut.Count);

        // The five oldest (0..4) were evicted; the newest surviving entry is 29.
        Assert.Equal("https://example.com/29", sut.Reopen()!.Url);
        Assert.DoesNotContain(sut.Entries, e => e.Url == "https://example.com/0");
    }
}
