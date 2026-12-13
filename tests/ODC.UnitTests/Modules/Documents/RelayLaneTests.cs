using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The lane of the signing relay (review R3-X03): the exchanges the whole server holds in memory at once are bounded by
/// <c>Signing:ProxyConcurrentRequests</c>, a request that gets no turn within the wait is refused, and a turn is given
/// back once. The relay's 503 <c>relay_busy</c> is in the integration tests (<c>SigningProxyTests</c>).
/// </summary>
public sealed class RelayLaneTests
{
    [Fact]
    public async Task No_more_exchanges_than_the_turns_are_under_way_and_a_late_one_is_refused_after_its_wait()
    {
        using var lane = new RelayLane(2, TimeSpan.FromMilliseconds(200));
        var first = await lane.EnterAsync(TestContext.Current.CancellationToken);
        var second = await lane.EnterAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(0, lane.Free);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(await lane.EnterAsync(TestContext.Current.CancellationToken));
        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(150), $"The request waited {watch.Elapsed}.");

        // A request waiting for a turn takes the one given back; a turn given back twice frees one place only.
        var waiting = lane.EnterAsync(TestContext.Current.CancellationToken);
        first.Dispose();
        first.Dispose();
        using var third = await waiting;
        Assert.NotNull(third);
        Assert.Equal(0, lane.Free);

        second.Dispose();
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public void The_lane_takes_its_size_from_the_settings_and_waits_briefly()
    {
        using var lane = new RelayLane(Options.Create(new SigningOptions { ProxyConcurrentRequests = 3 }));

        Assert.Equal(3, lane.Free);
        Assert.Equal(16, new SigningOptions().ProxyConcurrentRequests);
        Assert.Equal(TimeSpan.FromSeconds(5), RelayLane.Wait);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void The_number_of_exchanges_at_once_is_validated(int value, bool valid)
    {
        var options = new SigningOptions { ProxyConcurrentRequests = value };

        Assert.Equal(valid, Validator.TryValidateObject(options, new ValidationContext(options), [], validateAllProperties: true));
    }
}
