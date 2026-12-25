using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// The signals between the processes: each only wakes the work of the process that gets it, none goes back to the
/// broker, and without a connection nothing waits or fails.
/// </summary>
public sealed class SignalTests
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// What the first process has to tell the broker.
    /// </summary>
    private readonly BrokerOutgoing _outgoing;

    /// <summary>
    /// The signals of the first process.
    /// </summary>
    private readonly Signals _signals;

    /// <summary>
    /// What the second process has to tell the broker.
    /// </summary>
    private readonly BrokerOutgoing _otherOutgoing;

    /// <summary>
    /// The signals of the second process.
    /// </summary>
    private readonly Signals _otherSignals;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignalTests"/> class.
    /// </summary>
    public SignalTests()
    {
        (_outgoing, _signals) = Process();
        (_otherOutgoing, _otherSignals) = Process();
    }

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_signal_reaches_the_subscribers_of_the_others_and_never_its_sender()
    {
        var own = 0;
        List<Guid> received = [];
        var id = Guid.NewGuid();
        using var mine = _signals.Subscribe(SignalNames.WebhookDue, _ => own++);
        using var broken = _otherSignals.Subscribe(SignalNames.WebhookDue, static _ => throw new InvalidOperationException("The subscriber broke."));
        using var another = _otherSignals.Subscribe(SignalNames.IndexDue, static _ => Assert.Fail("Another signal."));

        using (_otherSignals.Subscribe(SignalNames.WebhookDue, ids => received.AddRange(ids)))
        {
            _signals.Publish(SignalNames.WebhookDue, id);
            Exchange();
        }

        Assert.Equal(0, own);
        Assert.Equal([id], received);
        _signals.Publish(SignalNames.WebhookDue, id);
        Exchange();
        Assert.Single(received);
    }

    [Fact]
    public async Task The_queues_wake_the_other_process_and_tell_nobody_in_turn()
    {
        var protection = new EphemeralDataProtectionProvider();
        using var email = new EmailQueue(protection, _signals);
        using var otherEmail = new EmailQueue(protection, _otherSignals);
        using var backups = new BackupQueue(_signals);
        using var otherBackups = new BackupQueue(_otherSignals);
        using var creation = new OrganizationCreationQueue(_signals);
        using var otherCreation = new OrganizationCreationQueue(_otherSignals);

        email.Wake();
        backups.Signal();
        creation.Signal();
        Exchange();

        Assert.True(await otherEmail.WaitAsync(TimeSpan.Zero, Token));
        Assert.True(await otherBackups.WaitAsync(TimeSpan.Zero, Token));
        Assert.True(await otherCreation.WaitAsync(TimeSpan.Zero, Token));

        // The process itself is woken too (it may be the one that does the work), and the other one answered nothing.
        Assert.True(await email.WaitAsync(TimeSpan.Zero, Token));
        Assert.False(_otherOutgoing.Signals.TryRead(out _));
    }

    [Fact]
    public void A_save_is_expected_by_the_other_dispatcher_after_the_grace_and_by_no_third()
    {
        var schedule = new OutboxSchedule(_time, _signals);
        var other = new OutboxSchedule(_time, _otherSignals);
        var organization = Guid.NewGuid();

        schedule.Announce(organization, _time.GetUtcNow());
        schedule.Expect(OutboxSchedule.Master, _time.GetUtcNow());
        Exchange();

        Assert.Equal(_time.GetUtcNow(), schedule.ExpectedAt(organization));
        Assert.Equal(_time.GetUtcNow() + OutboxMessage.Grace, other.ExpectedAt(organization));
        Assert.Null(other.ExpectedAt(OutboxSchedule.Master));
        Assert.False(_otherOutgoing.Signals.TryRead(out _));
    }

    [Fact]
    public async Task A_change_of_permissions_makes_the_other_process_read_them_again()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        using var otherMemory = new MemoryCache(new MemoryCacheOptions());
        var cache = new AccessCache(memory, _signals);
        var other = new AccessCache(otherMemory, _otherSignals);
        var reads = 0;
        Assert.Equal(1, await other.GetAsync("key", () => Task.FromResult(++reads)));

        cache.Changed();
        Exchange();

        Assert.Equal(2, await other.GetAsync("key", () => Task.FromResult(++reads)));
        Assert.False(_otherOutgoing.Signals.TryRead(out _));
    }

    [Fact]
    public async Task Without_a_connection_a_message_is_dropped_and_the_readiness_says_so()
    {
        var (outgoing, signals) = Process(connected: false);
        var health = new BrokerHealthCheck(outgoing);

        // An operator's command: the connection's service never runs there, and nothing is missed.
        Assert.False(outgoing.Send(new OutboxPointer(null, Guid.NewGuid(), [Guid.NewGuid()])));
        Assert.False(outgoing.FailedRecently);

        outgoing.Started();
        signals.Publish(SignalNames.EmailQueued);
        Assert.False(outgoing.Send(new OutboxPointer(null, Guid.NewGuid(), [Guid.NewGuid()])));
        Assert.True(outgoing.FailedRecently);
        Assert.False(outgoing.Signals.TryRead(out _));
        Assert.Equal(HealthStatus.Degraded, (await health.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        outgoing.Connected();
        Assert.Equal(HealthStatus.Degraded, (await health.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
        _time.Advance(BrokerOutgoing.FailureMemory);
        Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
    }

    [Fact]
    public void A_broker_that_does_not_keep_up_costs_messages_and_no_memory()
    {
        for (var index = 0; index < BrokerOutgoing.Capacity; index++)
        {
            Assert.True(_outgoing.Send(new OutboxPointer(null, Guid.NewGuid(), [Guid.NewGuid()])));
        }

        Assert.False(_outgoing.Send(new OutboxPointer(null, Guid.NewGuid(), [Guid.NewGuid()])));

        // A lost connection leaves nothing to be sent late: the sweep has it by then.
        _outgoing.Disconnected();
        Assert.False(_outgoing.Pointers.TryRead(out _));
    }

    /// <summary>
    /// Makes the signals of a process.
    /// </summary>
    /// <param name="connected">Whether the broker is connected.</param>
    /// <returns>What it has to tell the broker and its signals.</returns>
    private (BrokerOutgoing Outgoing, Signals Signals) Process(bool connected = true)
    {
        var throttle = new LogThrottle(_time);
        var outgoing = new BrokerOutgoing(_time, throttle, NullLogger<BrokerOutgoing>.Instance);
        if (connected)
        {
            outgoing.Started();
            outgoing.Connected();
        }

        return (outgoing, new Signals(outgoing, throttle, NullLogger<Signals>.Instance));
    }

    /// <summary>
    /// Does what the fanout exchange does with the first process's signals: gives each to every process.
    /// </summary>
    private void Exchange()
    {
        while (_outgoing.Signals.TryRead(out var message))
        {
            Assert.False(_signals.Receive(message.Body, _outgoing.Instance));
            Assert.True(_otherSignals.Receive(message.Body, _outgoing.Instance));
        }
    }
}
