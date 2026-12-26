using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.UnitTests.Infrastructure.Outbox;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// The delivery divided between a process that serves requests and a worker, on the real PostgreSQL and without a broker:
/// the test carries the pointers itself. The same handlers run exactly once and in the same order as in one process, and
/// a pointer that is lost, repeated or forged changes nothing of it.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class PointerDeliveryTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The clock of both processes.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// What the reactions did, wherever they ran.
    /// </summary>
    private readonly OutboxTests.Journal _journal = new();

    /// <summary>
    /// The process that serves the requests.
    /// </summary>
    private BrokerProcess? _web;

    /// <summary>
    /// The worker.
    /// </summary>
    private BrokerProcess? _worker;

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the process that serves the requests, connected to a broker (the test).
    /// </summary>
    private BrokerProcess Web
    {
        get
        {
            if (_web is null)
            {
                _web = new BrokerProcess(database, ProcessRole.Web, _time, _journal);
                _web.Outgoing.Started();
                _web.Outgoing.Connected();
            }

            return _web;
        }
    }

    /// <summary>
    /// Gets the worker.
    /// </summary>
    private BrokerProcess Worker => _worker ??= new BrokerProcess(database, ProcessRole.Worker, _time, _journal);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_web is not null)
        {
            await _web.DisposeAsync();
        }

        if (_worker is not null)
        {
            await _worker.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_request_sends_a_pointer_and_the_worker_runs_every_reaction_once()
    {
        database.Reset();
        var person = Guid.NewGuid();

        Assert.True((await Web.SendAsync(new OutboxTests.Leave(person))).IsSuccess);

        Assert.Empty(_journal.Entries);
        var pointer = Assert.Single(Web.TakePointers());
        var written = Assert.Single(await MessagesAsync());
        Assert.Null(pointer.Database);
        Assert.Equal(written.Batch, pointer.Batch);
        Assert.Equal([written.Id], pointer.Messages);

        Assert.Equal(PointerOutcome.Delivered, await Worker.Delivery.DeliverAsync(pointer, Token));
        Assert.Equal([$"recorded {person}", $"flaky {person}"], _journal.Entries);
        Assert.NotNull(Assert.Single(await MessagesAsync()).ProcessedAt);

        // The broker delivers at least once: the second time there is nothing left, for the sweep neither.
        Assert.Equal(PointerOutcome.Nothing, await Worker.Delivery.DeliverAsync(pointer, Token));
        Assert.Equal(0, await Worker.SweepAsync());
        Assert.Equal(2, _journal.Entries.Count);
    }

    [Fact]
    public async Task An_event_raised_after_the_last_save_gets_a_pointer_too()
    {
        database.Reset();
        var person = Guid.NewGuid();

        await Web.SendAsync(new OutboxTests.Leave(person, RaiseAfterSave: true));

        Assert.Equal(PointerOutcome.Delivered, await Worker.Delivery.DeliverAsync(Assert.Single(Web.TakePointers()), Token));
        Assert.Contains($"recorded {person}", _journal.Entries);
    }

    [Fact]
    public async Task What_was_rolled_back_or_refused_reaches_no_reaction()
    {
        database.Reset();

        await Web.SendAsync(new OutboxTests.Leave(Guid.NewGuid(), Fail: true));
        Assert.Empty(Web.TakePointers());

        // The pointer of a transaction that was rolled back names rows nobody wrote.
        await Web.SendAsync(new OutboxTests.Leave(Guid.NewGuid(), RolledBack: true));
        foreach (var pointer in Web.TakePointers())
        {
            Assert.Equal(PointerOutcome.Nothing, await Worker.Delivery.DeliverAsync(pointer, Token));
        }

        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task An_admission_goes_before_the_rest_of_its_batch_even_when_the_pointer_does_not_name_it()
    {
        database.Reset();
        var person = Guid.NewGuid();
        await Web.SendAsync(new OutboxTests.Leave(person, Admit: true));
        var pointer = Assert.Single(Web.TakePointers());
        var rest = (await MessagesAsync()).Where(static m => !m.GoesFirst).Select(static m => m.Id).ToList();
        Assert.Equal(2, pointer.Messages.Count);

        Assert.Equal(PointerOutcome.Delivered, await Worker.Delivery.DeliverAsync(pointer with { Messages = rest }, Token));

        Assert.Equal([$"admitted {person}", $"recorded {person}", $"flaky {person}"], _journal.Entries);
    }

    [Fact]
    public async Task While_the_admission_fails_the_rest_of_its_batch_waits_without_an_attempt()
    {
        database.Reset();
        var person = Guid.NewGuid();
        _journal.AdmitFailures = 1;
        await Web.SendAsync(new OutboxTests.Leave(person, Admit: true));

        await Worker.Delivery.DeliverAsync(Assert.Single(Web.TakePointers()), Token);

        Assert.Empty(_journal.Entries);
        var messages = await MessagesAsync();
        Assert.Equal(1, Assert.Single(messages, static m => m.GoesFirst).Attempts);
        var waiting = Assert.Single(messages, static m => !m.GoesFirst);
        Assert.Equal(0, waiting.Attempts);

        _time.SetUtcNow(messages.Max(static m => m.NextAttemptAt));
        await Worker.SweepAsync();
        Assert.Equal([$"admitted {person}", $"recorded {person}", $"flaky {person}"], _journal.Entries);
    }

    [Fact]
    public async Task A_failed_reaction_waits_for_its_pause_however_often_the_pointer_comes()
    {
        database.Reset();
        var person = Guid.NewGuid();
        _journal.FlakyFailures = 1;
        await Web.SendAsync(new OutboxTests.Leave(person));
        var pointer = Assert.Single(Web.TakePointers());

        await Worker.Delivery.DeliverAsync(pointer, Token);
        for (var again = 0; again < 5; again++)
        {
            Assert.Equal(PointerOutcome.Nothing, await Worker.Delivery.DeliverAsync(pointer, Token));
        }

        var message = Assert.Single(await MessagesAsync());
        Assert.Equal(1, message.Attempts);
        Assert.Equal(message.NextAttemptAt, Worker.Schedule.ExpectedAt(OutboxSchedule.Master));

        _time.SetUtcNow(message.NextAttemptAt);
        Assert.Equal(1, await Worker.SweepAsync());
        Assert.Equal([$"recorded {person}", $"flaky {person}"], _journal.Entries);
    }

    [Fact]
    public async Task A_worker_stopped_in_the_middle_repeats_no_finished_reaction()
    {
        database.Reset();
        var person = Guid.NewGuid();
        await Web.SendAsync(new OutboxTests.Leave(person));
        var pointer = Assert.Single(Web.TakePointers());
        _journal.HangFor = person;
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stopping.CancelAfter(TimeSpan.FromSeconds(2));

        // It throws, so the pointer is not acknowledged and the broker gives it to a worker again.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Worker.Delivery.DeliverAsync(pointer, stopping.Token));
        var stopped = Assert.Single(await MessagesAsync());
        Assert.Equal((0, null), (stopped.Attempts, stopped.ProcessedAt));

        _journal.HangFor = null;
        Assert.Equal(PointerOutcome.Delivered, await Worker.Delivery.DeliverAsync(pointer, Token));
        Assert.Single(_journal.Entries, $"recorded {person}");
        Assert.Single(_journal.Entries, $"flaky {person}");
    }

    [Fact]
    public async Task With_the_broker_down_the_request_succeeds_and_the_sweep_delivers_after_the_grace()
    {
        database.Reset();
        var person = Guid.NewGuid();
        Web.Outgoing.Disconnected();

        Assert.True((await Web.SendAsync(new OutboxTests.Leave(person))).IsSuccess);

        Assert.Empty(Web.TakePointers());
        Assert.True(Web.Outgoing.FailedRecently);
        Assert.Equal(0, Assert.Single(await MessagesAsync()).Attempts);
        Assert.Equal(0, await Worker.SweepAsync());

        _time.Advance(OutboxMessage.Grace);
        Assert.Equal(1, await Worker.SweepAsync());
        Assert.Equal([$"recorded {person}", $"flaky {person}"], _journal.Entries);
    }

    [Fact]
    public async Task A_forged_pointer_does_nothing()
    {
        database.Reset();
        await Web.SendAsync(new OutboxTests.Leave(Guid.NewGuid()));
        var pointer = Assert.Single(Web.TakePointers());

        // Another database than the one that holds the rows, rows that do not exist, a batch that is another's.
        Assert.Equal(PointerOutcome.Unavailable, await Worker.Delivery.DeliverAsync(pointer with { Database = Guid.NewGuid() }, Token));
        Assert.Equal(PointerOutcome.Nothing, await Worker.Delivery.DeliverAsync(pointer with { Messages = [Guid.NewGuid()] }, Token));
        Assert.Empty(_journal.Entries);
        Assert.Equal(0, Assert.Single(await MessagesAsync()).Attempts);

        // Rows that are dead stay the operator's.
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            var message = await setup.Set<OutboxMessage>().SingleAsync(Token);
            while (!message.Failed(_time.GetUtcNow(), "broken"))
            {
                // Until it is given up.
            }

            await setup.SaveChangesAsync(Token);
        }

        _time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(PointerOutcome.Nothing, await Worker.Delivery.DeliverAsync(pointer, Token));
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task A_pointer_waits_for_its_turn_in_the_database_and_is_put_off_when_it_stays_taken()
    {
        // Found live in the stack: the pointers of a busy organization each held a connection of its pool while they waited
        // for the outbox's lock, and the delivery that had the lock found none for its handlers.
        database.Reset();
        Assert.True((await Web.SendAsync(new OutboxTests.Leave(Guid.NewGuid()))).IsSuccess);
        var pointer = Assert.Single(Web.TakePointers());

        PointerOutcome outcome;
        using (Worker.Gate.TryEnter(OutboxSchedule.Master))
        {
            var waiting = Worker.Delivery.DeliverAsync(pointer, Token);
            Assert.Null(Worker.Gate.TryEnter(OutboxSchedule.Master));
            while (!waiting.IsCompleted)
            {
                _time.Advance(TimeSpan.FromSeconds(10));
                await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
            }

            outcome = await waiting;
        }

        // Nothing was read or delivered, and the dispatcher is told to look after the grace.
        Assert.Equal(PointerOutcome.PutOff, outcome);
        Assert.Empty(_journal.Entries);
        Assert.All(await MessagesAsync(), static message => Assert.Null(message.ProcessedAt));
        Assert.NotNull(Worker.Schedule.ExpectedAt(OutboxSchedule.Master));

        // The turn given back, the same pointer is delivered.
        Assert.Equal(PointerOutcome.Delivered, await Worker.Delivery.DeliverAsync(pointer, Token));
        Assert.NotEmpty(_journal.Entries);
    }

    [Fact]
    public async Task The_sweep_leaves_a_database_whose_pointer_is_being_delivered_for_its_next_round()
    {
        database.Reset();
        Assert.True((await Web.SendAsync(new OutboxTests.Leave(Guid.NewGuid()))).IsSuccess);
        _time.Advance(OutboxMessage.Grace + TimeSpan.FromSeconds(1));

        using (Worker.Gate.TryEnter(OutboxSchedule.Master))
        {
            Assert.Equal(0, await Worker.SweepAsync());
            Assert.Empty(_journal.Entries);
            Assert.Equal(_time.GetUtcNow() + OutboxDispatcher.Period, Worker.Schedule.ExpectedAt(OutboxSchedule.Master));
        }

        Assert.True(await Worker.SweepAsync() > 0);
        Assert.NotEmpty(_journal.Entries);
    }

    [Fact]
    public async Task Two_workers_never_deliver_one_message_twice()
    {
        // The real clock: a worker waits for the other one's lock.
        database.Reset();
        List<Guid> people = [.. Enumerable.Range(0, 10).Select(static _ => Guid.NewGuid())];
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.AddRange(people.Select(static person => IntegrationEvents.ToMessage(new LeftOrganization(person), DateTimeOffset.UtcNow)));
            await setup.SaveChangesAsync(Token);
        }

        var pointer = new OutboxPointer(null, Guid.NewGuid(), [.. (await MessagesAsync()).Select(static m => m.Id)]);
        await using var first = new BrokerProcess(database, ProcessRole.Worker, TimeProvider.System, _journal);
        await using var second = new BrokerProcess(database, ProcessRole.Worker, TimeProvider.System, _journal);

        var outcomes = await Task.WhenAll(first.Delivery.DeliverAsync(pointer, Token), second.Delivery.DeliverAsync(pointer, Token));

        Assert.Equal([PointerOutcome.Delivered, PointerOutcome.Nothing], outcomes.Order());
        Assert.Equal(people.Count * 2, _journal.Entries.Count);
        Assert.Equal(people.Count * 2, _journal.Entries.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    /// Reads the outbox of the master database.
    /// </summary>
    /// <returns>The messages.</returns>
    private async Task<List<OutboxMessage>> MessagesAsync()
    {
        await using var check = new MasterDbContext(database.MasterOptions);
        return await check.Set<OutboxMessage>().AsNoTracking().ToListAsync(Token);
    }
}
