using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.UnitTests.Infrastructure.Telemetry;

/// <summary>
/// The lines anybody can cause (audit RATE-06): one in an interval for each kind, with the number of times since.
/// </summary>
public sealed class LogThrottleTests
{
    [Fact]
    public void A_kind_is_logged_once_in_an_interval_with_the_number_since_the_last_line()
    {
        var clock = new FakeTimeProvider();
        var throttle = new LogThrottle(clock);

        Assert.Equal(1, throttle.Count("a"));
        Assert.Null(throttle.Count("a"));
        Assert.Null(throttle.Count("a"));
        Assert.Equal(1, throttle.Count("b"));

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(3, throttle.Count("a"));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(throttle.Count("a", TimeSpan.FromHours(1)));
    }
}
