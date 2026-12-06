using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Security;

namespace ODC.UnitTests.Modules.Identity;

/// <summary>
/// The sign-in throttle: a guessing source waits, the owner elsewhere does not, a guess from everywhere locks.
/// </summary>
public sealed class SignInThrottleTests
{
    /// <summary>
    /// The clock of the test.
    /// </summary>
    private readonly MovingClock _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_source_waits_after_the_free_failures_and_longer_after_each_further_one()
    {
        var throttle = new SignInThrottle(_clock);
        for (var i = 0; i < SignInThrottle.FreeFailures - 1; i++)
        {
            throttle.RecordPasswordFailure("user@example.com", "10.0.0.1");
            Assert.Null(throttle.Wait("user@example.com", "10.0.0.1"));
        }

        throttle.RecordPasswordFailure(" User@Example.com ", "10.0.0.1");
        var first = throttle.Wait("user@example.com", "10.0.0.1");
        Assert.Equal(TimeSpan.FromSeconds(30), first);

        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Null(throttle.Wait("user@example.com", "10.0.0.1"));
        throttle.RecordPasswordFailure("user@example.com", "10.0.0.1");
        Assert.Equal(TimeSpan.FromSeconds(60), throttle.Wait("user@example.com", "10.0.0.1"));

        // Another client and another account are not affected; the right password forgets the source.
        Assert.Null(throttle.Wait("user@example.com", "10.0.0.2"));
        Assert.Null(throttle.Wait("other@example.com", "10.0.0.1"));
        throttle.Forget("user@example.com", "10.0.0.1");
        Assert.Null(throttle.Wait("user@example.com", "10.0.0.1"));
    }

    [Fact]
    public void An_ipv6_client_counts_by_its_64_prefix()
    {
        var throttle = new SignInThrottle(_clock);
        for (var i = 0; i < SignInThrottle.FreeFailures; i++)
        {
            throttle.RecordPasswordFailure("user@example.com", $"2001:db8:1:2::{i + 1:x}");
        }

        Assert.NotNull(throttle.Wait("user@example.com", "2001:db8:1:2:ffff::9"));
        Assert.Null(throttle.Wait("user@example.com", "2001:db8:1:3::1"));
        Assert.Equal(ClientAddress.Key("10.0.0.1"), ClientAddress.Key("::ffff:10.0.0.1"));
    }

    [Fact]
    public void Only_failures_from_everywhere_reach_the_account_lock()
    {
        var throttle = new SignInThrottle(_clock);
        for (var i = 1; i < SignInThrottle.AccountLockThreshold; i++)
        {
            Assert.False(throttle.RecordPasswordFailure("user@example.com", $"10.0.{i / 256}.{i % 256}"));
        }

        Assert.True(throttle.RecordPasswordFailure("user@example.com", "10.1.0.1"));
    }

    [Fact]
    public void Every_failure_past_the_lock_threshold_locks_the_account_again_while_the_guessing_goes_on()
    {
        var throttle = new SignInThrottle(_clock);
        for (var i = 1; i <= SignInThrottle.AccountLockThreshold; i++)
        {
            throttle.RecordPasswordFailure("user@example.com", $"10.0.{i / 256}.{i % 256}");
        }

        // The lockout ends; the next wrong passwords from new sources lock again, and the hour starts again with each.
        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(SignInThrottle.AccountLockout);
            Assert.True(throttle.RecordPasswordFailure("user@example.com", $"10.2.0.{i}"));
        }

        _clock.Advance(TimeSpan.FromMinutes(59));
        Assert.True(throttle.RecordPasswordFailure("user@example.com", "10.3.0.1"));

        // An hour without a failure: counting starts over.
        _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        Assert.False(throttle.RecordPasswordFailure("user@example.com", "10.4.0.1"));
    }

    /// <summary>
    /// A clock the test moves by hand.
    /// </summary>
    /// <param name="now">The starting moment.</param>
    private sealed class MovingClock(DateTimeOffset now) : TimeProvider
    {
        /// <summary>
        /// The current moment.
        /// </summary>
        private DateTimeOffset _now = now;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => _now;

        /// <summary>
        /// Moves the clock forward.
        /// </summary>
        /// <param name="by">The time to add.</param>
        public void Advance(TimeSpan by) => _now += by;
    }
}
