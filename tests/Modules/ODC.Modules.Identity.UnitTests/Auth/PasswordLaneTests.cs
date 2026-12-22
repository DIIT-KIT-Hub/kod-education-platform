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
    public void The_answer_is_a_busy_server_that_names_a_time()
    {
        var error = PasswordLane.Busy();

        Assert.Equal(PasswordLane.BusyCode, error.Code);
        Assert.NotNull(error.RetryAfter);
    }
}
