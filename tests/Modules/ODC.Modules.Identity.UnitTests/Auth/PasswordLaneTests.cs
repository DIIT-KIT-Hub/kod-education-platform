using ODC.Modules.Identity.Auth.Services;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The passwords hashed at once by anonymous requests (audit RATE-09).
/// </summary>
public sealed class PasswordLaneTests
{
    [Fact]
    public async Task A_request_waits_for_a_turn_and_gives_up_after_a_while()
    {
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(1);
        var first = Assert.IsAssignableFrom<IDisposable>(await lane.EnterAsync(token));

        Assert.Null(await lane.EnterAsync(token));

        var next = lane.EnterAsync(token);
        Assert.False(next.IsCompleted);
        first.Dispose();
        using var second = await next;
        Assert.NotNull(second);

        // A turn given back twice frees one place only.
        first.Dispose();
        Assert.Null(await lane.EnterAsync(token));
    }

    [Fact]
    public async Task Strangers_who_took_every_turn_leave_the_known_devices_theirs()
    {
        // Review R1-C06: an owner on their own computer waited behind a flood of anonymous sign-ins.
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(1, 1);
        using var stranger = await lane.EnterAsync(token);
        Assert.NotNull(stranger);

        var known = lane.EnterKnownAsync(token);
        Assert.True(known.IsCompletedSuccessfully);
        var owner = await known;
        Assert.NotNull(owner);

        // The turn kept for them is never a stranger's, taken or free.
        owner.Dispose();
        Assert.Null(await lane.EnterAsync(token));
    }

    [Fact]
    public async Task A_known_device_takes_a_free_turn_of_anybody_first()
    {
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(1, 1);
        using var first = await lane.EnterKnownAsync(token);
        using var second = await lane.EnterKnownAsync(token);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Null(await lane.EnterKnownAsync(token));
    }

    [Fact]
    public async Task A_known_device_that_waits_takes_a_turn_of_anybody_that_comes_free()
    {
        // Review R4-D02: it waited for the kept turns alone, while the others stood empty.
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(1, 1);
        var shared = await lane.EnterKnownAsync(token);
        using var kept = await lane.EnterKnownAsync(token);
        Assert.NotNull(shared);
        Assert.NotNull(kept);

        var next = lane.EnterKnownAsync(token);
        Assert.False(next.IsCompleted);
        shared.Dispose();

        using var turn = await next;
        Assert.NotNull(turn);

        // It took that one turn and left the other line: the kept turn, still held, is not counted twice, and nothing is
        // free for a stranger or another known device.
        Assert.Null(await lane.EnterAsync(token));
        Assert.Null(await lane.EnterKnownAsync(token));
    }

    [Fact]
    public async Task A_known_device_that_waits_takes_a_kept_turn_that_comes_free_and_leaves_the_line_of_the_others()
    {
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(1, 1);
        using var shared = await lane.EnterKnownAsync(token);
        var kept = await lane.EnterKnownAsync(token);
        Assert.NotNull(shared);
        Assert.NotNull(kept);

        var next = lane.EnterKnownAsync(token);
        Assert.False(next.IsCompleted);
        kept.Dispose();
        var turn = await next;
        Assert.NotNull(turn);

        // The turn of anybody that comes free now is a stranger's: the known device does not stand in that line any more.
        var stranger = lane.EnterAsync(token);
        Assert.False(stranger.IsCompleted);
        shared.Dispose();
        using var taken = await stranger;
        Assert.NotNull(taken);

        // And the kept turn it holds goes back once.
        turn.Dispose();
        using var again = await lane.EnterKnownAsync(token);
        Assert.NotNull(again);
        Assert.Null(await lane.EnterKnownAsync(token));
    }

    [Fact]
    public async Task Known_devices_that_wait_while_turns_come_and_go_lose_no_turn_and_take_none_twice()
    {
        // Both lines move at once, so a waiting device may win both turns in the same moment: it keeps one.
        var token = TestContext.Current.CancellationToken;
        using var lane = new PasswordLane(2, 2);
        var counting = new Lock();
        var held = 0;
        var most = 0;

        await Task.WhenAll(Enumerable.Range(0, 400).Select(_ => Task.Run(HashAsync, token)));

        Assert.InRange(most, 1, 4);

        // Every turn is back: four at once again, and no fifth.
        var all = new List<IDisposable?>();
        for (var index = 0; index < 4; index++)
        {
            var free = lane.EnterKnownAsync(token);
            Assert.True(free.IsCompletedSuccessfully);
            all.Add(await free);
        }

        Assert.All(all, static turn => Assert.NotNull(turn));
        Assert.Null(await lane.EnterKnownAsync(token));
        all.ForEach(static turn => turn?.Dispose());

        async Task HashAsync()
        {
            using var turn = await lane.EnterKnownAsync(token);
            Assert.NotNull(turn);
            lock (counting)
            {
                held++;
                most = Math.Max(most, held);
            }

            await Task.Yield();
            lock (counting)
            {
                held--;
            }
        }
    }

    [Fact]
    public async Task A_known_device_whose_request_ends_leaves_both_lines_and_holds_nothing()
    {
        using var lane = new PasswordLane(1, 1);
        var shared = await lane.EnterKnownAsync(TestContext.Current.CancellationToken);
        var kept = await lane.EnterKnownAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(shared);
        Assert.NotNull(kept);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var waiting = lane.EnterKnownAsync(request.Token);
        Assert.False(waiting.IsCompleted);
        await request.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        // Neither turn that comes free afterwards is given to the request that is gone.
        shared.Dispose();
        kept.Dispose();
        using var first = await lane.EnterAsync(TestContext.Current.CancellationToken);
        using var second = await lane.EnterKnownAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(16, 4)]
    public void A_quarter_of_the_turns_is_kept(int processors, int reserved)
        => Assert.Equal(reserved, PasswordLane.ReservedOf(processors));

    [Fact]
    public void The_answer_is_a_busy_server_that_names_a_time()
    {
        var error = PasswordLane.Busy();

        Assert.Equal(PasswordLane.BusyCode, error.Code);
        Assert.NotNull(error.RetryAfter);
    }
}
