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
