using ODC.Platform.Shared.Text;

namespace ODC.Platform.UnitTests.Shared;

public sealed class KyivTimeTests
{
    [Theory]
    [InlineData(2026, 1, 15, 2026, 1, 14, 22)] // winter: UTC+2
    [InlineData(2026, 7, 15, 2026, 7, 14, 21)] // summer: UTC+3
    [InlineData(2026, 10, 25, 2026, 10, 24, 21)] // the day daylight saving time ends starts in summer time
    [InlineData(2026, 10, 26, 2026, 10, 25, 22)]
    public void Kyiv_days_start_at_local_midnight(int year, int month, int day, int utcYear, int utcMonth, int utcDay, int utcHour)
    {
        var start = KyivTime.StartOfDay(new DateOnly(year, month, day));

        Assert.Equal(new DateTimeOffset(utcYear, utcMonth, utcDay, utcHour, 0, 0, TimeSpan.Zero), start);
    }

    [Fact]
    public void The_days_at_the_edges_of_the_calendar_have_moments_too()
    {
        // A filter of a list carries whatever day was sent (security test of 2026-12-28, S3-01: the audit log answered
        // 500 for "from 0001-01-01" and "to 9999-12-31").
        Assert.Equal(DateTimeOffset.MinValue, KyivTime.StartOfDay(DateOnly.MinValue));
        Assert.Equal(DateTimeOffset.MaxValue, KyivTime.StartOfNextDay(DateOnly.MaxValue));
        Assert.True(KyivTime.StartOfDay(DateOnly.MaxValue) > new DateTimeOffset(9999, 12, 30, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(KyivTime.StartOfDay(new DateOnly(2026, 7, 16)), KyivTime.StartOfNextDay(new DateOnly(2026, 7, 15)));
    }
}
