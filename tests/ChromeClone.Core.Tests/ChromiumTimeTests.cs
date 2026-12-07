using ChromeClone.Core.Data;
using Xunit;

namespace ChromeClone.Core.Tests;

public class ChromiumTimeTests
{
    // 真机 Edge Default/History 实测的 max(last_visit_time)，本地 15:18:07（UTC+8）→ UTC 07:18:07。
    private const long EdgeSampleUs = 13441101487909843L;

    [Fact]
    public void FromChromiumMicroseconds_RealEdgeSample_MatchesExpectedUtcComponents()
    {
        var utc = ChromiumTime.FromChromiumMicroseconds(EdgeSampleUs);

        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(2026, utc.Year);
        Assert.Equal(12, utc.Month);
        Assert.Equal(7, utc.Day);
        Assert.Equal(7, utc.Hour);
        Assert.Equal(18, utc.Minute);
        Assert.Equal(7, utc.Second);
    }

    [Fact]
    public void FromChromiumMicroseconds_RoundTrip_PreservesValue()
    {
        var back = ChromiumTime.ToChromiumMicroseconds(
            ChromiumTime.FromChromiumMicroseconds(EdgeSampleUs));

        Assert.Equal(EdgeSampleUs, back);
    }

    [Fact]
    public void FromChromiumMicroseconds_Zero_MapsTo1601Epoch()
    {
        var utc = ChromiumTime.FromChromiumMicroseconds(0);

        Assert.Equal(new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc), utc);
    }

    [Fact]
    public void ToChromiumMicroseconds_UtcWholeSecond_RoundTripsExactly()
    {
        var utc = new DateTime(2026, 12, 7, 7, 18, 7, DateTimeKind.Utc);

        var us = ChromiumTime.ToChromiumMicroseconds(utc);

        Assert.Equal(utc, ChromiumTime.FromChromiumMicroseconds(us));
    }

    [Fact]
    public void ToChromiumMicroseconds_LocalKind_DoesNotThrow()
    {
        var local = new DateTime(2026, 12, 7, 15, 18, 7, DateTimeKind.Local);

        var ex = Record.Exception(() => ChromiumTime.ToChromiumMicroseconds(local));

        Assert.Null(ex);
    }
}
