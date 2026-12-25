using ODC.Processing.Core.Lanes;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

public sealed class WorkLaneTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_full_lane_refuses_at_once_and_a_turn_given_back_goes_to_whoever_waits()
    {
        using var lane = new WorkLane(places: 1, waiting: 1, TimeSpan.FromSeconds(30));
        var first = await lane.EnterAsync(Token);
        var second = lane.EnterAsync(Token);

        Assert.NotNull(first);
        Assert.False(second.IsCompleted);
        Assert.Null(await lane.EnterAsync(Token));

        first.Dispose();
        first.Dispose();
        using var turn = await second;
        Assert.NotNull(turn);

        // Given back twice, the first turn made room for one request, not for two.
        var third = lane.EnterAsync(Token);
        Assert.False(third.IsCompleted);
        turn.Dispose();
        (await third)?.Dispose();
    }

    [Fact]
    public async Task Whoever_waited_too_long_or_gave_up_leaves_no_place_taken()
    {
        using var lane = new WorkLane(places: 1, waiting: 1, TimeSpan.FromMilliseconds(50));
        var held = await lane.EnterAsync(Token);
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();

        Assert.Null(await lane.EnterAsync(Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lane.EnterAsync(gone.Token));

        held?.Dispose();
        using var next = await lane.EnterAsync(Token);
        Assert.NotNull(next);
    }
}
