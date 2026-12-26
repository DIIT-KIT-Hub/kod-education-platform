using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// How often one sign-in renews its tokens: each server enforces its share of the limits, one at least.
/// </summary>
public sealed class RenewalLimiterTests
{
    /// <summary>
    /// The clock of the test.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData(1, 30, 300, 5)]
    [InlineData(2, 15, 150, 3)]
    [InlineData(3, 10, 100, 2)]
    [InlineData(64, 1, 5, 1)]
    public void A_server_allows_its_share_of_each_limit(int servers, int rotations, int repeats, int refusedProofs)
    {
        var limiter = new RenewalLimiter(_clock, servers);
        var signIn = Guid.NewGuid();

        // Each is counted apart: one used up leaves the others whole.
        Assert.Equal(rotations, CountUntilPaused(() => limiter.FindPause(signIn, rotates: true), () => limiter.Count(signIn, rotated: true)));
        Assert.Equal(repeats, CountUntilPaused(() => limiter.FindPause(signIn, rotates: false), () => limiter.Count(signIn, rotated: false)));
        Assert.Equal(refusedProofs, CountUntilPaused(() => limiter.FindProofPause(signIn), () => limiter.CountRefusedProof(signIn)));
        Assert.Null(limiter.FindPause(Guid.NewGuid(), rotates: true));

        _clock.Advance(RenewalLimiter.Period);
        Assert.Null(limiter.FindPause(signIn, rotates: true));
        Assert.Null(limiter.FindPause(signIn, rotates: false));
        Assert.Null(limiter.FindProofPause(signIn));
    }

    /// <summary>
    /// Counts until the limiter asks to wait.
    /// </summary>
    /// <param name="findPause">Asks the limiter.</param>
    /// <param name="count">Counts one.</param>
    /// <returns>How many it allowed.</returns>
    private static int CountUntilPaused(Func<TimeSpan?> findPause, Action count)
    {
        var allowed = 0;
        while (findPause() is null && allowed < 1000)
        {
            count();
            allowed++;
        }

        Assert.Equal(RenewalLimiter.Period, findPause());
        return allowed;
    }
}
