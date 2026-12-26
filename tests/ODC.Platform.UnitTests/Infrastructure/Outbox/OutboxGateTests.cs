using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Outbox;

namespace ODC.Platform.UnitTests.Infrastructure.Outbox;

/// <summary>
/// Tests of the turns of one process in the databases' outboxes.
/// </summary>
public sealed class OutboxGateTests
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void One_delivery_has_a_database_at_a_time_and_another_database_is_free()
    {
        var gate = new OutboxGate(_time);
        var database = Guid.NewGuid();

        using var turn = gate.TryEnter(database);

        Assert.NotNull(turn);
        Assert.Null(gate.TryEnter(database));
        using var other = gate.TryEnter(OutboxSchedule.Master);
        Assert.NotNull(other);
    }

    [Fact]
    public async Task Whoever_waits_gets_the_turn_once_it_is_given_back()
    {
        var gate = new OutboxGate(_time);
        var database = Guid.NewGuid();
        var first = gate.TryEnter(database);

        var waiting = gate.EnterAsync(database, TimeSpan.FromSeconds(30), Token);
        Assert.False(waiting.IsCompleted);
        first!.Dispose();

        using var second = await waiting;
        Assert.NotNull(second);
        Assert.Null(gate.TryEnter(database));
    }

    [Fact]
    public async Task A_wait_that_ran_out_takes_no_turn_afterwards()
    {
        var gate = new OutboxGate(_time);
        var database = Guid.NewGuid();
        var first = gate.TryEnter(database);

        var waiting = gate.EnterAsync(database, TimeSpan.FromSeconds(30), Token);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Null(await waiting);

        // The turn given back belongs to the next one, not to the wait that gave up.
        first!.Dispose();
        using var next = gate.TryEnter(database);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task A_cancelled_wait_throws_and_a_turn_is_given_back_only_once()
    {
        var gate = new OutboxGate(_time);
        var database = Guid.NewGuid();
        var first = gate.TryEnter(database);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var waiting = gate.EnterAsync(database, TimeSpan.FromSeconds(30), stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        first!.Dispose();
        first.Dispose();
        using var one = gate.TryEnter(database);
        Assert.NotNull(one);
        Assert.Null(gate.TryEnter(database));
    }
}
