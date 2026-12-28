using System.Diagnostics;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Events;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace ODC.Platform.UnitTests.Infrastructure.Outbox;

/// <summary>
/// The transactional outbox on the real PostgreSQL: an integration event is written in the save of the change that
/// raised it, the request delivers it once it succeeded, a failed handler is tried again by the dispatcher (and only that
/// handler: the inbox remembers the others), a message gives up after ten failures, and old messages go away. The
/// request's pipeline runs over the handlers of this file (<see cref="Leave"/>, <see cref="Recorder"/>,
/// <see cref="Flaky"/>).
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class OutboxTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The reactions of this file to <see cref="LeftOrganization"/>.
    /// </summary>
    private const int Handlers = 7;

    /// <summary>
    /// The clock of the outbox.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The statements the services ran on the master database.
    /// </summary>
    private readonly SqlRecorder _sql = new();

    /// <summary>
    /// The services (built on first use, after the database was emptied).
    /// </summary>
    private ServiceProvider? _provider;

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets what the handlers recorded.
    /// </summary>
    private Journal Log => Provider.GetRequiredService<Journal>();

    /// <summary>
    /// Gets the services: the request pipeline of this file's handlers over the master database with the outbox.
    /// </summary>
    private ServiceProvider Provider => _provider ??= new ServiceCollection()
        .AddLogging()
        .AddSingleton<TimeProvider>(_time)
        .AddSingleton<ICurrentUser, SomeoneSignedIn>()
        .AddSingleton<Journal>()
        .AddSingleton<OutboxSchedule>()
        .AddSingleton<OutboxStatus>()
        .AddSingleton<UnwritableOutbox>()
        .AddScoped<OrganizationContext>()
        .AddScoped<OutboxLedger>()
        .AddScoped<OutboxInterceptor>()
        .AddScoped<OutboxDelivery>()
        .AddScoped<DeliveredMessage>()
        .AddScoped<PendingAudit>()
        .AddScoped<PendingAuditInterceptor>()
        .AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<OutboxDelivery>())
        .AddScoped(provider => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions)
            .AddInterceptors(provider.GetRequiredService<PendingAuditInterceptor>(), provider.GetRequiredService<OutboxInterceptor>(), provider.GetRequiredService<UnwritableOutbox>(), _sql)
            .Options))
        .AddScoped<IDomainEventSource>(static provider => provider.GetRequiredService<MasterDbContext>())
        .AddSingleton<IStepUp, ScriptedStepUp>()
        .AddMessaging(typeof(OutboxTests).Assembly)
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    /// <summary>
    /// Gets the schedule of the dispatcher.
    /// </summary>
    private OutboxSchedule Schedule => Provider.GetRequiredService<OutboxSchedule>();

    public void Dispose() => _provider?.Dispose();

    [Fact]
    public async Task An_integration_event_is_written_with_its_change_and_delivered_once_by_the_request()
    {
        database.Reset();
        var person = Guid.NewGuid();

        Assert.True((await SendAsync(new Leave(person))).IsSuccess);

        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
        var message = Assert.Single(await MessagesAsync());
        Assert.Equal("people.left-organization", message.Type);
        Assert.Contains(person.ToString(), message.Payload, StringComparison.Ordinal);
        Assert.Equal(_time.GetUtcNow(), message.ProcessedAt);
        Assert.Equal(0, message.Attempts);
        Assert.Equal(Handlers, await InboxAsync(message.Id));

        // A later round finds nothing due: the message is processed.
        Assert.Equal(0, (await RoundAsync()).Processed);
        Assert.Equal(2, Log.Entries.Count);
    }

    [Fact]
    public async Task A_request_that_fails_before_saving_writes_and_delivers_nothing()
    {
        database.Reset();

        Assert.False((await SendAsync(new Leave(Guid.NewGuid(), Fail: true))).IsSuccess);

        Assert.Empty(Log.Entries);
        Assert.Empty(await MessagesAsync());
    }

    [Fact]
    public async Task A_save_rolled_back_with_its_transaction_delivers_nothing()
    {
        database.Reset();

        Assert.True((await SendAsync(new Leave(Guid.NewGuid(), RolledBack: true))).IsSuccess);

        Assert.Empty(Log.Entries);
        Assert.Empty(await MessagesAsync());
    }

    [Fact]
    public async Task An_event_raised_after_the_last_save_is_written_and_delivered_too()
    {
        database.Reset();
        var person = Guid.NewGuid();

        Assert.True((await SendAsync(new Leave(person, RaiseAfterSave: true))).IsSuccess);

        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
        Assert.NotNull(Assert.Single(await MessagesAsync()).ProcessedAt);
    }

    [Fact]
    public async Task An_event_raised_after_the_last_save_is_written_again_after_a_failure()
    {
        database.Reset();
        var person = Guid.NewGuid();
        (Log.UnwritableType, Log.WriteFailures) = ("people.left-organization", 3);

        Assert.True((await WithTimePassingAsync(SendAsync(new Leave(person, RaiseAfterSave: true)))).IsSuccess);

        Assert.Equal(0, Log.WriteFailures);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
        Assert.NotNull(Assert.Single(await MessagesAsync()).ProcessedAt);
        Assert.Equal(0, Provider.GetRequiredService<OutboxStatus>().CountLost(_time.GetUtcNow()));
    }

    [Fact]
    public async Task An_event_that_cannot_be_written_at_all_is_told_to_the_operator_for_a_day()
    {
        database.Reset();
        (Log.UnwritableType, Log.WriteFailures) = ("people.left-organization", int.MaxValue);

        // The change is made: failing the request would invite the person to make it again.
        Assert.True((await WithTimePassingAsync(SendAsync(new Leave(Guid.NewGuid(), RaiseAfterSave: true)))).IsSuccess);

        Assert.Empty(Log.Entries);
        Assert.Empty(await MessagesAsync());
        var status = Provider.GetRequiredService<OutboxStatus>();
        Assert.Equal(1, status.CountLost(_time.GetUtcNow()));
        Assert.Equal(0, status.CountLost(_time.GetUtcNow() + OutboxStatus.AlertWindow));
    }

    [Fact]
    public async Task A_reaction_whose_own_events_cannot_be_written_fails_and_raises_them_again()
    {
        database.Reset();
        var person = Guid.NewGuid();
        Log.RaiseFor = person;
        (Log.UnwritableType, Log.WriteFailures) = ("organizations.guests-admitted", int.MaxValue);

        Assert.True((await WithTimePassingAsync(SendAsync(new Leave(person)))).IsSuccess);

        // Nothing is lost: the message whose reaction it was is delivered again.
        var failed = Assert.Single(await MessagesAsync());
        Assert.Equal((1, (DateTimeOffset?)null), (failed.Attempts, failed.ProcessedAt));
        Assert.Contains(nameof(Writer), failed.Error, StringComparison.Ordinal);
        Assert.Equal(0, Provider.GetRequiredService<OutboxStatus>().CountLost(_time.GetUtcNow()));

        Log.WriteFailures = 0;
        _time.Advance(TimeSpan.FromMinutes(1));
        await RoundAsync();

        Assert.Contains($"admitted {person}", Log.Entries);
        Assert.All(await MessagesAsync(), static m => Assert.NotNull(m.ProcessedAt));
    }

    [Fact]
    public async Task A_failed_handler_is_tried_again_by_the_dispatcher_without_running_the_others_again()
    {
        database.Reset();
        var person = Guid.NewGuid();
        Log.FlakyFailures = 1;

        Assert.True((await SendAsync(new Leave(person))).IsSuccess);

        Assert.Equal([$"recorded {person}"], Log.Entries);
        var failed = Assert.Single(await MessagesAsync());
        Assert.Null(failed.ProcessedAt);
        Assert.Equal(1, failed.Attempts);
        Assert.Contains("The reaction broke.", failed.Error, StringComparison.Ordinal);
        Assert.Equal(Handlers - 1, await InboxAsync(failed.Id));

        // Not due yet (five seconds after the first failure).
        Assert.Equal(0, (await RoundAsync()).Processed);

        _time.Advance(TimeSpan.FromSeconds(5));
        var round = await RoundAsync();

        Assert.Equal(1, round.Processed);
        Assert.Equal(0, round.Pending);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
        var processed = Assert.Single(await MessagesAsync());
        Assert.NotNull(processed.ProcessedAt);
        Assert.Null(processed.Error);
        Assert.Equal(Handlers, await InboxAsync(processed.Id));
    }

    [Fact]
    public async Task A_change_saved_by_a_request_that_failed_afterwards_is_delivered_by_the_dispatcher_after_the_grace()
    {
        database.Reset();
        var person = Guid.NewGuid();

        Assert.False((await SendAsync(new Leave(person, FailAfterSave: true))).IsSuccess);

        Assert.Empty(Log.Entries);
        Assert.Null(Assert.Single(await MessagesAsync()).ProcessedAt);

        _time.Advance(OutboxMessage.Grace - TimeSpan.FromSeconds(1));
        Assert.Equal(0, (await RoundAsync()).Processed);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await RoundAsync()).Processed);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
    }

    [Fact]
    public async Task A_late_delivery_of_a_change_whose_trace_was_not_sampled_still_names_that_trace()
    {
        // Review R4-C06: the stored trace context was read as a local parent, and the tracer gives a child of a local
        // parent that was not sampled no span at all, so the log lines and audit entries of the dispatcher's delivery named
        // no trace. The real tracer with nothing sampled, as a host with Telemetry:TraceSamplingRatio = 0 has it.
        database.Reset();
        using var tracer = Sdk.CreateTracerProviderBuilder()
            .AddSource(OdcTelemetry.Name)
            .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(0)))
            .Build();
        Assert.NotNull(tracer);
        var person = Guid.NewGuid();
        string trace;
        using (var request = OdcTelemetry.Source.StartActivity("a request of the test", ActivityKind.Server))
        {
            Assert.NotNull(request);
            Assert.False(request.Recorded);
            trace = request.TraceId.ToHexString();
            Assert.False((await SendAsync(new Leave(person, FailAfterSave: true))).IsSuccess);
        }

        var written = Assert.Single(await MessagesAsync());
        Assert.Null(written.ProcessedAt);
        Assert.Contains(trace, written.TraceParent, StringComparison.Ordinal);
        Assert.Null(OdcTelemetry.CurrentTraceId());

        _time.Advance(OutboxMessage.Grace);
        Log.WatchDelivery = true;
        Assert.Equal(1, (await RoundAsync()).Processed);

        Assert.Equal(trace, Assert.Single(Log.Traces));
    }

    [Fact]
    public async Task A_message_whose_handler_keeps_failing_is_given_up_after_ten_attempts()
    {
        database.Reset();
        Log.FlakyFailures = int.MaxValue;
        await SendAsync(new Leave(Guid.NewGuid()));

        var round = default(OutboxDispatcher.RoundCounts);
        for (var attempt = 2; attempt <= OutboxMessage.MaxAttempts; attempt++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            round = await RoundAsync();
        }

        var dead = Assert.Single(await MessagesAsync());
        Assert.Equal(OutboxMessage.MaxAttempts, dead.Attempts);
        Assert.Equal(_time.GetUtcNow(), dead.DeadAt);
        Assert.Null(dead.ProcessedAt);
        Assert.Equal((0, 0L, 1L), (round.Processed, round.Pending, round.Dead));

        // A dead message is not tried again; it is removed after 30 days, and the inbox rows of the handlers that had it
        // live as long as it does (review R4-W04).
        _time.Advance(TimeSpan.FromDays(29));
        Assert.Equal(1L, (await RoundAsync()).Dead);
        Assert.Equal(1, Log.Entries.Count(static e => e.StartsWith("recorded", StringComparison.Ordinal)));
        Assert.Equal(Handlers - 1, await InboxAsync(dead.Id));
        _time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(0L, (await RoundAsync()).Dead);
        Assert.Empty(await MessagesAsync());
        Assert.Equal(0, await InboxAsync(dead.Id));
    }

    [Fact]
    public async Task A_dead_message_brought_back_weeks_later_runs_only_the_reactions_that_had_not_had_it()
    {
        // Review R4-W04: the inbox rows went after a week while a dead message was kept a month, so the operator's retry
        // in the weeks between ran every reaction that had already succeeded a second time.
        database.Reset();
        var person = Guid.NewGuid();
        Log.FlakyFailures = int.MaxValue;
        await SendAsync(new Leave(person));
        for (var attempt = 2; attempt <= OutboxMessage.MaxAttempts; attempt++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            await RoundAsync();
        }

        var dead = Assert.Single(await MessagesAsync());
        Assert.NotNull(dead.DeadAt);
        Assert.Equal(Handlers - 1, await InboxAsync(dead.Id));

        // Three weeks on, past the week a processed message is kept: the sweeps keep the dead message's inbox rows.
        _time.Advance(TimeSpan.FromDays(21));
        Assert.Equal(1L, (await RoundAsync()).Dead);
        Assert.Equal(Handlers - 1, await InboxAsync(dead.Id));

        Log.FlakyFailures = 0;
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            Assert.Equal([dead.Id], (await Administration().RetryAsync(master, dead.Id, Token)).Select(static m => m.Id));
        }

        Assert.Equal(1, (await RoundAsync()).Processed);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
        Assert.Equal(Handlers, await InboxAsync(dead.Id));
    }

    [Fact]
    public async Task A_message_of_an_unknown_event_fails_instead_of_disappearing()
    {
        database.Reset();
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(new OutboxMessage("people.renamed-long-ago", "{}", _time.GetUtcNow() - OutboxMessage.Grace));
            await setup.SaveChangesAsync(Token);
        }

        var round = await RoundAsync();

        Assert.Equal((0, 1L), (round.Processed, round.Pending));
        var message = Assert.Single(await MessagesAsync());
        Assert.Equal(1, message.Attempts);
        Assert.Equal("Unknown integration event people.renamed-long-ago", message.Error);
    }

    [Fact]
    public async Task A_reaction_that_cannot_be_created_fails_its_message_without_stopping_the_round()
    {
        database.Reset();
        var person = Guid.NewGuid();
        Log.Unbuildable = true;

        // The request's own delivery cannot create the reactions (a dependency its scope cannot give): the change stays.
        Assert.True((await SendAsync(new Leave(person))).IsSuccess);
        var failed = Assert.Single(await MessagesAsync());
        Assert.Equal(1, failed.Attempts);
        Assert.Contains(nameof(NoOrganizationException), failed.Error, StringComparison.Ordinal);

        // The dispatcher counts it as a failed attempt too, and delivers it once the reaction can be created.
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal((0, 1L), ((await RoundAsync()).Processed, (await MessagesAsync()).LongCount(static m => m.ProcessedAt == null)));
        Assert.Equal(2, Assert.Single(await MessagesAsync()).Attempts);

        Log.Unbuildable = false;
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(1, (await RoundAsync()).Processed);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
    }

    [Fact]
    public async Task A_payload_that_cannot_be_read_fails_its_message_and_the_others_are_delivered()
    {
        database.Reset();
        var person = Guid.NewGuid();
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(new OutboxMessage("people.left-organization", "{\"userId\":\"nobody\"}", _time.GetUtcNow() - OutboxMessage.Grace - TimeSpan.FromSeconds(1)));
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(person), _time.GetUtcNow() - OutboxMessage.Grace));
            await setup.SaveChangesAsync(Token);
        }

        var round = await RoundAsync();

        Assert.Equal((1, 1L), (round.Processed, round.Pending));
        var broken = Assert.Single(await MessagesAsync(), static m => m.ProcessedAt == null);
        Assert.Equal(1, broken.Attempts);
        Assert.Contains("JsonException", broken.Error, StringComparison.Ordinal);
        Assert.Equal([$"recorded {person}", $"flaky {person}"], Log.Entries);
    }

    [Fact]
    public async Task The_handlers_know_which_message_they_deliver_and_only_while_they_do()
    {
        database.Reset();
        Log.WatchDelivery = true;

        await SendAsync(new Leave(Guid.NewGuid()));

        var message = Assert.Single(await MessagesAsync());
        Assert.Equal([message.Id], Log.Delivered);
        await using var scope = Provider.CreateAsyncScope();
        Assert.Null(scope.ServiceProvider.GetRequiredService<DeliveredMessage>().Id);
    }

    [Fact]
    public async Task Processed_messages_and_their_inbox_rows_go_away_after_a_week()
    {
        database.Reset();
        await SendAsync(new Leave(Guid.NewGuid()));

        _time.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await RoundAsync();
        var message = Assert.Single(await MessagesAsync());
        Assert.Equal(Handlers, await InboxAsync(message.Id));

        _time.Advance(TimeSpan.FromMinutes(2));
        await RoundAsync();
        Assert.Empty(await MessagesAsync());
        Assert.Equal(0, await InboxAsync(message.Id));
    }

    [Fact]
    public async Task Another_server_delivering_the_same_database_makes_a_round_skip_it()
    {
        database.Reset();
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(Guid.NewGuid()), _time.GetUtcNow() - OutboxMessage.Grace));
            await setup.SaveChangesAsync(Token);
        }

        // The other server holds the outbox's lock of this database.
        await using var other = new MasterDbContext(database.MasterOptions);
        await other.Database.OpenConnectionAsync(Token);
        Assert.True(await other.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({OutboxDispatcher.LockKey}) AS \"Value\"").SingleAsync(Token));

        var skipped = await RoundAsync();
        Assert.Equal((0, 1L), (skipped.Processed, skipped.Pending));
        Assert.Empty(Log.Entries);

        // The visit is planned again in a moment.
        Assert.Equal(_time.GetUtcNow() + OutboxDispatcher.Period, Schedule.ExpectedAt(OutboxSchedule.Master));

        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OutboxDispatcher.LockKey})", Token);
        Assert.Equal(1, (await RoundAsync(sweep: false)).Processed);
    }

    [Fact]
    public async Task An_organization_whose_visit_failed_is_visited_again_after_a_period()
    {
        // Review R4-Q07: a failed visit of the master was planned again, one of an organization was left to the next
        // sweep (its expectation was already taken).
        database.Reset();
        var organization = new Organization(Guid.NewGuid(), "FAIL", "Організація", "odc_tests_fail");
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), _time.GetUtcNow());
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(organization);
            await setup.SaveChangesAsync(Token);
        }

        var factory = Provider.GetRequiredService<IServiceScopeFactory>();
        using var registry = new OrganizationRegistry(factory, _time);
        var schema = new OrganizationSchema();
        var dispatcher = new OutboxDispatcher(factory, registry, schema, new OrganizationScopes(factory, schema, NullLogger<OrganizationScopes>.Instance), new OutboxStatus(), Schedule, new OutboxGate(_time), _time, NullLogger<OutboxDispatcher>.Instance);

        // These services hold no organization's database: the organization's visit fails, the master's goes on.
        await dispatcher.RunOnceAsync(Token);

        Assert.Equal(_time.GetUtcNow() + OutboxDispatcher.Period, Schedule.ExpectedAt(organization.Id));
    }

    [Fact]
    public async Task A_sweep_of_a_database_with_nothing_due_reads_it_once_without_its_lock_and_plans_the_visit()
    {
        database.Reset();
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(Guid.NewGuid()), _time.GetUtcNow()));
            await setup.SaveChangesAsync(Token);
        }

        // Another server holds the lock: a sweep that finds nothing due never asks for it.
        await using var other = new MasterDbContext(database.MasterOptions);
        await other.Database.OpenConnectionAsync(Token);
        Assert.True(await other.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({OutboxDispatcher.LockKey}) AS \"Value\"").SingleAsync(Token));

        Assert.Equal(new OutboxDispatcher.RoundCounts(0, 1, 0), await RoundAsync());
        Assert.Equal(_time.GetUtcNow() + OutboxMessage.Grace, Schedule.ExpectedAt(OutboxSchedule.Master));
        Assert.False(Schedule.TakeDue(OutboxSchedule.Master, _time.GetUtcNow()));
        Assert.True(Schedule.TakeDue(OutboxSchedule.Master, _time.GetUtcNow() + OutboxMessage.Grace));
        Assert.Null(Schedule.ExpectedAt(OutboxSchedule.Master));
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OutboxDispatcher.LockKey})", Token);
    }

    [Fact]
    public async Task A_request_and_a_failed_delivery_tell_the_dispatcher_when_to_look()
    {
        database.Reset();
        Log.FlakyFailures = 1;

        await SendAsync(new Leave(Guid.NewGuid()));

        // Written now (due for the dispatcher after the grace), failed now (due again after five seconds): the earlier.
        var failed = Assert.Single(await MessagesAsync());
        Assert.Equal(failed.NextAttemptAt, Schedule.ExpectedAt(OutboxSchedule.Master));
        Assert.Equal(_time.GetUtcNow() + TimeSpan.FromSeconds(5), failed.NextAttemptAt);
    }

    [Fact]
    public async Task A_message_added_to_a_save_directly_tells_the_dispatcher_too()
    {
        database.Reset();
        await using var scope = Provider.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var message = IntegrationEvents.ToMessage(new LeftOrganization(Guid.NewGuid()), _time.GetUtcNow() - OutboxMessage.Grace);
        master.Add(message);
        await master.SaveChangesAsync(Token);

        // Due at once: the next visit takes it, no sweep needed.
        Assert.Equal(message.NextAttemptAt, Schedule.ExpectedAt(OutboxSchedule.Master));
        Assert.Equal(1, (await RoundAsync(sweep: false)).Processed);
    }

    [Fact]
    public async Task A_reaction_that_wipes_its_unit_of_work_and_keeps_failing_is_counted_paused_and_given_up_while_newer_messages_go_through()
    {
        database.Reset();
        var stuck = Guid.NewGuid();
        Log.WipeFor = stuck;

        await SendAsync(new Leave(stuck));
        var first = Assert.Single(await MessagesAsync());
        Assert.Equal(1, first.Attempts);
        Assert.Contains("The reaction wiped its work.", first.Error, StringComparison.Ordinal);
        Assert.Equal(Handlers - 1, await InboxAsync(first.Id));

        // Every later round counts an attempt with its pause; a newer message is delivered meanwhile.
        var later = Guid.NewGuid();
        await SendAsync(new Leave(later));
        var round = default(OutboxDispatcher.RoundCounts);
        for (var attempt = 2; attempt <= OutboxMessage.MaxAttempts; attempt++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            round = await RoundAsync();
            Assert.Equal(attempt, (await MessagesAsync()).Single(m => m.Id == first.Id).Attempts);
        }

        var dead = (await MessagesAsync()).Single(m => m.Id == first.Id);
        Assert.NotNull(dead.DeadAt);
        Assert.NotNull((await MessagesAsync()).Single(m => m.Id != first.Id).ProcessedAt);
        Assert.Equal((0L, 1L), (round.Pending, round.Dead));
        Assert.Contains($"recorded {later}", Log.Entries);

        // What the failing reaction wrote before it wiped its unit of work never reached the database.
        await using var check = new MasterDbContext(database.MasterOptions);
        Assert.Empty(await check.UnitTypes.Where(t => t.Name == stuck.ToString()).ToListAsync(Token));
    }

    [Fact]
    public async Task A_delivery_stopped_by_the_server_stopping_is_no_failed_attempt()
    {
        database.Reset();
        var person = Guid.NewGuid();
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(person), _time.GetUtcNow() - OutboxMessage.Grace));
            await setup.SaveChangesAsync(Token);
        }

        Log.HangFor = person;
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stopping.CancelAfter(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RoundAsync(token: stopping.Token));

        var message = Assert.Single(await MessagesAsync());
        Assert.Equal((0, null), (message.Attempts, message.Error));
        Assert.Null(message.ProcessedAt);

        // The reactions that had it before the stop keep their inbox rows; the next round runs only the rest.
        var before = await InboxAsync(message.Id);
        Assert.InRange(before, 0, Handlers - 1);
        Log.HangFor = null;
        Assert.Equal(1, (await RoundAsync()).Processed);
        Assert.Equal(Handlers, await InboxAsync(message.Id));
    }

    [Fact]
    public async Task A_reaction_is_audited_as_the_system_naming_the_event_and_the_reaction()
    {
        database.Reset();
        var person = Guid.NewGuid();
        Log.WriteFor = person;

        await SendAsync(new Leave(person));

        await using var check = new MasterDbContext(database.MasterOptions);
        var entry = Assert.Single(await check.AuditEntries.ToListAsync(Token));
        Assert.Equal(AuditActions.DataChanged, entry.Action);
        Assert.Null(entry.UserId);
        Assert.Null(entry.UserName);
        Assert.Null(entry.IpAddress);
        Assert.Equal("people.left-organization → Writer", entry.Details);
        Assert.Equal(nameof(UnitType), entry.EntityType);
        var type = await check.UnitTypes.SingleAsync(t => t.Name == person.ToString(), Token);
        Assert.Equal(type.Id.ToString(), entry.EntityId);
    }

    [Fact]
    public async Task Admissions_go_before_the_other_events_of_their_change()
    {
        database.Reset();
        var person = Guid.NewGuid();
        var admitted = new GuestsAdmitted(Guid.NewGuid(), [person]);

        var ordered = IntegrationEventOrder.Sort<IIntegrationEvent>([new LeftOrganization(person), admitted, new LeftOrganization(Guid.NewGuid())]);

        Assert.Same(admitted, ordered[0]);
        Assert.IsType<LeftOrganization>(ordered[1]);
        Assert.Equal(person, ((LeftOrganization)ordered[1]).UserId);
    }

    [Fact]
    public async Task The_other_events_of_a_request_wait_while_its_admission_is_not_delivered()
    {
        // Review R4-Q01: an admission that failed keeps the rest of its batch back (no attempt counted), and the round
        // that delivers it delivers them after it.
        database.Reset();
        var person = Guid.NewGuid();
        Log.AdmitFailures = 1;

        Assert.True((await SendAsync(new Leave(person, Admit: true))).IsSuccess);

        Assert.Empty(Log.Entries);
        var messages = await MessagesAsync();
        var admission = Assert.Single(messages, static m => m.GoesFirst);
        var departure = Assert.Single(messages, static m => !m.GoesFirst);
        Assert.Equal("organizations.guests-admitted", admission.Type);
        Assert.Equal(admission.Batch, departure.Batch);
        Assert.Equal((1, 0), (admission.Attempts, departure.Attempts));
        Assert.Null(departure.ProcessedAt);
        Assert.Equal(admission.NextAttemptAt, departure.NextAttemptAt);
        Assert.Equal(0, await InboxAsync(departure.Id));

        _time.Advance(TimeSpan.FromSeconds(5));
        var round = await RoundAsync();

        Assert.Equal(2, round.Processed);
        Assert.Equal([$"admitted {person}", $"recorded {person}", $"flaky {person}"], Log.Entries);
        Assert.All(await MessagesAsync(), static m => Assert.NotNull(m.ProcessedAt));
    }

    [Fact]
    public async Task The_dispatcher_delivers_an_admission_before_its_batch_and_a_dead_one_keeps_nothing_waiting()
    {
        database.Reset();
        var (waiting, freed) = (Guid.NewGuid(), Guid.NewGuid());
        var (batch, deadBatch) = (Guid.NewGuid(), Guid.NewGuid());
        var at = _time.GetUtcNow() - OutboxMessage.Grace;
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            // Written in the order a crash may leave them: the departure first, its admission after it.
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(waiting), at, batch));
            setup.Add(IntegrationEvents.ToMessage(new GuestsAdmitted(Guid.NewGuid(), [waiting]), at, batch));

            // An admission given up long ago: the rest of its batch goes without it.
            var dead = IntegrationEvents.ToMessage(new GuestsAdmitted(Guid.NewGuid(), [freed]), at, deadBatch);
            for (var attempt = 0; attempt < OutboxMessage.MaxAttempts; attempt++)
            {
                dead.Failed(at, "gone");
            }

            setup.Add(dead);
            setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(freed), at, deadBatch));
            await setup.SaveChangesAsync(Token);
        }

        Log.AdmitFailures = 1;
        var round = await RoundAsync();

        Assert.Equal(1, round.Processed);
        Assert.Equal([$"recorded {freed}", $"flaky {freed}"], Log.Entries);
        var held = Assert.Single(await MessagesAsync(), m => m.Batch == batch && !m.GoesFirst);
        Assert.Equal((0, (DateTimeOffset?)null), (held.Attempts, held.ProcessedAt));

        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(2, (await RoundAsync()).Processed);
        Assert.Equal([$"recorded {freed}", $"flaky {freed}", $"admitted {waiting}", $"recorded {waiting}", $"flaky {waiting}"], Log.Entries);
    }

    [Fact]
    public async Task An_admission_written_after_a_whole_page_of_its_batch_is_delivered_by_the_first_visit()
    {
        // Review R4-V01: the page of a visit is cut by the moment the messages were written; a batch whose admission was
        // written after more than a page of its other messages had them put off again and again while the admission never
        // came to the page. The visit takes the due admission in, delivers it first, then the page.
        database.Reset();
        var person = Guid.NewGuid();
        var batch = Guid.NewGuid();
        var at = _time.GetUtcNow() - OutboxMessage.Grace - TimeSpan.FromSeconds(1);
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            for (var index = 0; index < OutboxDispatcher.BatchSize; index++)
            {
                setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(person), at, batch));
            }

            setup.Add(IntegrationEvents.ToMessage(new GuestsAdmitted(Guid.NewGuid(), [person]), at + TimeSpan.FromSeconds(1), batch));
            await setup.SaveChangesAsync(Token);
        }

        var round = await RoundAsync(sweep: false);

        Assert.Equal(OutboxDispatcher.BatchSize + 1, round.Processed);
        Assert.Equal($"admitted {person}", Log.Entries[0]);
        Assert.Equal(OutboxDispatcher.BatchSize, Log.Entries.Count(e => e == $"recorded {person}"));
        Assert.All(await MessagesAsync(), static m => Assert.Equal((0, true), (m.Attempts, m.ProcessedAt is not null)));
    }

    [Fact]
    public async Task The_operator_lists_brings_back_and_discards_dead_messages_and_each_change_is_audited()
    {
        // Review R4-Q06: the tool behind "outbox dead|retry|discard".
        database.Reset();
        var (revived, discarded, waiting) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var at = _time.GetUtcNow() - TimeSpan.FromDays(1);
        OutboxMessage Dead(Guid person, string error)
        {
            var message = IntegrationEvents.ToMessage(new LeftOrganization(person), at);
            for (var attempt = 0; attempt < OutboxMessage.MaxAttempts; attempt++)
            {
                message.Failed(at, error);
            }

            return message;
        }

        var first = Dead(revived, "The reaction broke.");
        var second = Dead(discarded, "Still broken.");
        var pending = IntegrationEvents.ToMessage(new LeftOrganization(waiting), _time.GetUtcNow() - OutboxMessage.Grace);
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.AddRange(first, second, pending);
            setup.Add(new InboxMessage(second.Id, "ODC.Some.Reaction", at));
            await setup.SaveChangesAsync(Token);
        }

        var tool = Administration();
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            var dead = await OutboxAdministration.ListDeadAsync(master, Token);

            // Both died in the same millisecond: compare them as a set.
            Assert.Equal(new[] { first.Id, second.Id }.Order(), dead.Select(static m => m.Id).Order());
            var listed = Assert.Single(dead, m => m.Id == first.Id);
            Assert.Equal(("people.left-organization", OutboxMessage.MaxAttempts, "The reaction broke."), (listed.Type, listed.Attempts, listed.Error));

            // Only a dead message is discarded: a waiting one and an unknown one are left alone.
            Assert.Null(await tool.DiscardAsync(master, pending.Id, Token));
            Assert.Null(await tool.DiscardAsync(master, Guid.NewGuid(), Token));
            Assert.Equal(second.Id, (await tool.DiscardAsync(master, second.Id, Token))?.Id);
            Assert.Empty(await tool.RetryAsync(master, pending.Id, Token));
            Assert.Equal([first.Id], (await tool.RetryAsync(master, null, Token)).Select(static m => m.Id));
        }

        var messages = await MessagesAsync();
        Assert.DoesNotContain(messages, m => m.Id == second.Id);

        // A discarded message takes the inbox rows of its handlers with it (review R4-W04).
        Assert.Equal(0, await InboxAsync(second.Id));
        var back = Assert.Single(messages, m => m.Id == first.Id);
        Assert.Equal((0, (DateTimeOffset?)null, _time.GetUtcNow()), (back.Attempts, back.DeadAt, back.NextAttemptAt));
        await using (var check = new MasterDbContext(database.MasterOptions))
        {
            var entries = await check.AuditEntries.AsNoTracking().OrderBy(static e => e.Action).ToListAsync(Token);
            Assert.Equal([AuditActions.OutboxDiscarded, AuditActions.OutboxRetried], entries.Select(static e => e.Action));
            Assert.Equal([second.Id.ToString(), first.Id.ToString()], entries.Select(static e => e.EntityId));
            Assert.All(entries, static e => Assert.Equal("outbox", e.UserName));
            Assert.All(entries, e => Assert.DoesNotContain(revived.ToString(), e.Details, StringComparison.Ordinal));
            Assert.Contains("Still broken.", entries[0].Details, StringComparison.Ordinal);
        }

        // The message brought back is delivered by the next round.
        var round = await RoundAsync();
        Assert.Equal(2, round.Processed);
        Assert.Contains($"recorded {revived}", Log.Entries);
        Assert.Equal(0, round.Dead);
    }

    [Fact]
    public async Task What_a_discarded_messages_error_says_stays_out_of_the_organizations_trail()
    {
        // Review R4-W05: an organization's administrators read its trail, and the text of a failure may quote another
        // organization's data or the platform's database.
        database.Reset();
        var dead = IntegrationEvents.ToMessage(new LeftOrganization(Guid.NewGuid()), _time.GetUtcNow() - TimeSpan.FromDays(1));
        for (var attempt = 0; attempt < OutboxMessage.MaxAttempts; attempt++)
        {
            dead.Failed(_time.GetUtcNow(), "ODC.Some.Reaction: PostgresException: 23505: duplicate key (email)=(someone@odc.local)");
        }

        await using (var setup = new OrganizationDbContext(database.OrganizationOptions))
        {
            setup.Add(dead);
            await setup.SaveChangesAsync(Token);
        }

        await using (var organization = new OrganizationDbContext(database.OrganizationOptions))
        {
            var gone = await Administration().DiscardAsync(organization, dead.Id, Token);

            // The operator still reads the whole error: it goes to the log and the platform's trail.
            Assert.Contains("someone@odc.local", gone?.Error, StringComparison.Ordinal);
        }

        await using var check = new OrganizationDbContext(database.OrganizationOptions);
        var entry = Assert.Single(await check.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal(AuditActions.OutboxDiscarded, entry.Action);
        Assert.StartsWith("people.left-organization: dead since ", entry.Details, StringComparison.Ordinal);
        Assert.EndsWith("last error: PostgresException", entry.Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ODC.Some.Reaction: InvalidOperationException: secret", "InvalidOperationException")]
    [InlineData("NoOrganizationException: secret", "NoOrganizationException")]
    [InlineData("ODC.Some.Reaction: PostgresException: 23505: SecretException: x", "PostgresException")]
    [InlineData("Unknown integration event people.renamed: TheirException", "TheirException")]
    [InlineData("Unknown integration event people.renamed", "no exception")]
    [InlineData("the secret: of PersonException", "no exception")]
    [InlineData("", "no exception")]
    [InlineData(null, "no exception")]
    public void Only_the_exceptions_name_is_taken_from_an_error(string? error, string expected)
        => Assert.Equal(expected, OutboxAdministration.FailureOf(error));

    [Fact]
    public async Task The_messages_that_wait_for_an_admission_are_postponed_in_one_save()
    {
        // Review R4-V07: a page of them took a save each, before anything else of the visit was delivered.
        database.Reset();
        var person = Guid.NewGuid();
        var batch = Guid.NewGuid();
        var at = _time.GetUtcNow() - OutboxMessage.Grace;
        const int Waiting = 20;
        await using (var setup = new MasterDbContext(database.MasterOptions))
        {
            setup.Add(IntegrationEvents.ToMessage(new GuestsAdmitted(Guid.NewGuid(), [person]), at, batch));
            for (var index = 0; index < Waiting; index++)
            {
                setup.Add(IntegrationEvents.ToMessage(new LeftOrganization(person), at, batch));
            }

            await setup.SaveChangesAsync(Token);
        }

        Log.AdmitFailures = 1;
        _sql.Clear();
        Assert.Equal(0, (await RoundAsync(sweep: false)).Processed);

        // One save for the failed admission, one for everything that waits for it.
        Assert.Equal(2, _sql.Commands.Count(static c => c.Contains("UPDATE outbox_messages", StringComparison.Ordinal)));
        var waiting = (await MessagesAsync()).Where(static m => !m.GoesFirst).ToList();
        Assert.Equal(Waiting, waiting.Count);
        Assert.All(waiting, m => Assert.Equal((0, _time.GetUtcNow() + TimeSpan.FromSeconds(5)), (m.Attempts, m.NextAttemptAt)));
    }

    [Fact]
    public void Every_integration_event_has_one_stable_name_and_survives_its_json()
    {
        var types = ServerAssemblies.Types()
            .Where(static t => t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEvent).IsAssignableFrom(t))
            .ToHashSet();

        Assert.Equal(types, IntegrationEvents.All.Values.ToHashSet());
        Assert.All(IntegrationEvents.All, static pair => Assert.Matches("^[a-z]+\\.[a-z-]+$", pair.Key));

        IIntegrationEvent[] samples =
        [
            new TicketStatusChanged(Guid.NewGuid(), Guid.NewGuid(), TicketStatus.Resolved),
            new GuestsAdmitted(Guid.NewGuid(), [Guid.NewGuid(), Guid.NewGuid()]),
            new NewsCommentPosted(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null),
            new ChatMessageEdited(Guid.NewGuid(), Guid.NewGuid()),
            new NewsCommentEdited(Guid.NewGuid(), Guid.NewGuid()),
        ];
        foreach (var sample in samples)
        {
            var read = IntegrationEvents.Read(IntegrationEvents.ToMessage(sample, DateTimeOffset.UnixEpoch));
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(sample, sample.GetType()), System.Text.Json.JsonSerializer.Serialize(read, sample.GetType()));
        }

        Assert.Contains("\"Resolved\"", IntegrationEvents.ToMessage(samples[0], DateTimeOffset.UnixEpoch).Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Reactions_to_integration_events_depend_on_nothing_of_the_request()
    {
        // The dispatcher delivers without a request: nobody is signed in and there is no HTTP context.
        Type[] requestOnly = [typeof(ICurrentUser), typeof(Microsoft.AspNetCore.Http.IHttpContextAccessor)];
        var handlers = ServerAssemblies.All.SelectMany(MessagingServiceCollectionExtensions.FindEventHandlers).ToList();
        var offenders = handlers
            .Where(static h => typeof(IIntegrationEvent).IsAssignableFrom(h.Contract.GetGenericArguments()[0]))
            .Where(h => h.Handler.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Any(c => c.GetParameters().Any(p => requestOnly.Contains(p.ParameterType))))
            .Select(static h => h.Handler.Name)
            .ToList();

        Assert.Empty(offenders);
        Assert.Contains(handlers, static h => typeof(IIntegrationEvent).IsAssignableFrom(h.Contract.GetGenericArguments()[0]));
    }

    /// <summary>
    /// The operator's tool for a context the test gives it.
    /// </summary>
    /// <returns>The tool.</returns>
    private OutboxAdministration Administration() => new(null!, null!, _time, NullLogger<OutboxAdministration>.Instance);

    /// <summary>
    /// Sends a request through the pipeline in a scope of its own.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SendAsync(Leave request)
    {
        await using var scope = Provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IRequestHandler<Leave, Result>>().HandleAsync(request, Token);
    }

    /// <summary>
    /// Lets the clock go on while work waits for its pauses.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="work">The work.</param>
    /// <returns>Its result.</returns>
    private async Task<T> WithTimePassingAsync<T>(Task<T> work)
    {
        while (!work.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
        }

        return await work;
    }

    /// <summary>
    /// Runs one dispatcher round over the master database in a scope of its own.
    /// </summary>
    /// <param name="sweep">Whether the round is a sweep (reads the counts first).</param>
    /// <param name="token">The cancellation token (the test's by default).</param>
    /// <returns>The counts of the round.</returns>
    private async Task<OutboxDispatcher.RoundCounts> RoundAsync(bool sweep = true, CancellationToken? token = null)
    {
        await using var scope = Provider.CreateAsyncScope();
        var dispatcher = new OutboxDispatcher(Provider.GetRequiredService<IServiceScopeFactory>(), null!, null!, null!, new OutboxStatus(), Schedule, new OutboxGate(_time), _time, NullLogger<OutboxDispatcher>.Instance);
        return await dispatcher.DispatchRoundAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<MasterDbContext>(), null, sweep, token ?? Token);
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

    /// <summary>
    /// Counts the handlers that had a message.
    /// </summary>
    /// <param name="messageId">The message.</param>
    /// <returns>The inbox rows.</returns>
    private async Task<int> InboxAsync(Guid messageId)
    {
        await using var check = new MasterDbContext(database.MasterOptions);
        return await check.Set<InboxMessage>().CountAsync(i => i.MessageId == messageId, Token);
    }

    /// <summary>
    /// A request whose change makes a person leave (raises <see cref="LeftOrganization"/>, an integration event).
    /// </summary>
    /// <param name="UserId">The person.</param>
    /// <param name="Fail">Whether the handler fails before saving.</param>
    /// <param name="FailAfterSave">Whether the handler fails after saving.</param>
    /// <param name="RaiseAfterSave">Whether the event is raised after the save.</param>
    /// <param name="RolledBack">Whether the save happens in a transaction that is rolled back.</param>
    /// <param name="Admit">Whether the change also admits the person somewhere (raises <see cref="GuestsAdmitted"/> after
    /// the departure: its order puts it first).</param>
    [NoPermission("A request of the tests.")]
    internal sealed record Leave(Guid UserId, bool Fail = false, bool FailAfterSave = false, bool RaiseAfterSave = false, bool RolledBack = false, bool Admit = false) : ICommand<Result>;

    /// <summary>
    /// What the reactions did, and how often <see cref="Flaky"/> still fails.
    /// </summary>
    internal sealed class Journal
    {
        /// <summary>
        /// Gets the entries.
        /// </summary>
        public List<string> Entries { get; } = [];

        /// <summary>
        /// Gets the messages <see cref="Watcher"/> saw being delivered.
        /// </summary>
        public List<Guid> Delivered { get; } = [];

        /// <summary>
        /// Gets the trace identifiers of the work <see cref="Watcher"/> ran in, one per delivery it saw (null outside a
        /// trace).
        /// </summary>
        public List<string?> Traces { get; } = [];

        /// <summary>
        /// Gets or sets how many more times <see cref="Flaky"/> fails.
        /// </summary>
        public int FlakyFailures { get; set; }

        /// <summary>
        /// Gets or sets how many more times <see cref="Admitter"/> fails.
        /// </summary>
        public int AdmitFailures { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether <see cref="Picky"/> cannot be created.
        /// </summary>
        public bool Unbuildable { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether <see cref="Watcher"/> records the message being delivered.
        /// </summary>
        public bool WatchDelivery { get; set; }

        /// <summary>
        /// Gets or sets the person whose departure <see cref="Wiper"/> fails on, after wiping its unit of work.
        /// </summary>
        public Guid? WipeFor { get; set; }

        /// <summary>
        /// Gets or sets the person whose departure <see cref="Hanger"/> waits on until the delivery is cancelled.
        /// </summary>
        public Guid? HangFor { get; set; }

        /// <summary>
        /// Gets or sets the person whose departure <see cref="Writer"/> records as a unit type in the master database.
        /// </summary>
        public Guid? WriteFor { get; set; }

        /// <summary>
        /// Gets or sets the person whose departure makes <see cref="Writer"/> raise an event it does not save.
        /// </summary>
        public Guid? RaiseFor { get; set; }

        /// <summary>
        /// Gets or sets the event whose messages <see cref="UnwritableOutbox"/> refuses.
        /// </summary>
        public string? UnwritableType { get; set; }

        /// <summary>
        /// Gets or sets how many more saves of such messages fail.
        /// </summary>
        public int WriteFailures { get; set; }
    }

    /// <summary>
    /// Handles <see cref="Leave"/>: raises the event and saves the master database (only the outbox changes).
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="domainEvents">The events of the handler.</param>
    internal sealed class LeaveHandler(MasterDbContext db, DomainEvents domainEvents) : IRequestHandler<Leave, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Leave request, CancellationToken cancellationToken)
        {
            if (!request.RaiseAfterSave)
            {
                domainEvents.Raise(new LeftOrganization(request.UserId));
            }

            if (request.Admit)
            {
                domainEvents.Raise(new GuestsAdmitted(Guid.NewGuid(), [request.UserId]));
            }

            if (request.Fail)
            {
                return Result.Failure(Error.Validation("Ні."));
            }

            if (request.RolledBack)
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.RollbackAsync(cancellationToken);
                return Result.Success();
            }

            await db.SaveChangesAsync(cancellationToken);
            if (request.RaiseAfterSave)
            {
                domainEvents.Raise(new LeftOrganization(request.UserId));
            }

            return request.FailAfterSave ? Result.Failure(Error.Validation("Ні.")) : Result.Success();
        }
    }

    /// <summary>
    /// A reaction that always works.
    /// </summary>
    /// <param name="journal">The journal.</param>
    internal sealed class Recorder(Journal journal) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            journal.Entries.Add($"recorded {domainEvent.UserId}");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The reaction to an admission (like the platform's <c>GuestAdmission</c>), failing while
    /// <see cref="Journal.AdmitFailures"/> says so.
    /// </summary>
    /// <param name="journal">The journal.</param>
    internal sealed class Admitter(Journal journal) : IDomainEventHandler<GuestsAdmitted>
    {
        /// <inheritdoc />
        public Task HandleAsync(GuestsAdmitted domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            if (journal.AdmitFailures > 0)
            {
                journal.AdmitFailures--;
                throw new InvalidOperationException("The admission broke.");
            }

            journal.Entries.AddRange(domainEvent.UserIds.Select(static id => $"admitted {id}"));
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A reaction that fails while <see cref="Journal.FlakyFailures"/> says so.
    /// </summary>
    /// <param name="journal">The journal.</param>
    internal sealed class Flaky(Journal journal) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            if (journal.FlakyFailures > 0)
            {
                journal.FlakyFailures--;
                throw new InvalidOperationException("The reaction broke.");
            }

            journal.Entries.Add($"flaky {domainEvent.UserId}");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A reaction that cannot be created while <see cref="Journal.Unbuildable"/> says so (like one that needs the database
    /// of an organization in the master database's round).
    /// </summary>
    internal sealed class Picky : IDomainEventHandler<LeftOrganization>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Picky"/> class.
        /// </summary>
        /// <param name="journal">The journal.</param>
        public Picky(Journal journal)
        {
            ArgumentNullException.ThrowIfNull(journal);
            if (journal.Unbuildable)
            {
                throw new NoOrganizationException();
            }
        }

        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// A reaction that records the message it is delivered with.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="delivered">The message being delivered.</param>
    internal sealed class Watcher(Journal journal, DeliveredMessage delivered) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            if (journal.WatchDelivery && delivered.Id is { } id)
            {
                journal.Delivered.Add(id);
                journal.Traces.Add(OdcTelemetry.CurrentTraceId());
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A reaction that writes into its unit of work, wipes it (like a slice retrying a race) and fails, for one person.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="db">The master database of the reaction's scope.</param>
    internal sealed class Wiper(Journal journal, MasterDbContext db) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            if (journal.WipeFor != domainEvent.UserId)
            {
                return Task.CompletedTask;
            }

            db.UnitTypes.Add(new UnitType($"w{Guid.NewGuid():N}"[..20], domainEvent.UserId.ToString(), isOrganization: false));
            db.DiscardChanges();
            throw new InvalidOperationException("The reaction wiped its work.");
        }
    }

    /// <summary>
    /// A reaction that waits for one person until its delivery is cancelled (the server stops).
    /// </summary>
    /// <param name="journal">The journal.</param>
    internal sealed class Hanger(Journal journal) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            return journal.HangFor == domainEvent.UserId ? Task.Delay(Timeout.Infinite, cancellationToken) : Task.CompletedTask;
        }
    }

    /// <summary>
    /// A reaction that saves a unit type named after one person (a change of data the audit records), or raises an event
    /// of its own without a save.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="db">The master database of the reaction's scope.</param>
    /// <param name="domainEvents">The events of the reaction.</param>
    internal sealed class Writer(Journal journal, MasterDbContext db, DomainEvents domainEvents) : IDomainEventHandler<LeftOrganization>
    {
        /// <inheritdoc />
        public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            if (journal.WriteFor == domainEvent.UserId)
            {
                db.UnitTypes.Add(new UnitType($"r{Guid.NewGuid():N}"[..20], domainEvent.UserId.ToString(), isOrganization: false));
                await db.SaveChangesAsync(cancellationToken);
            }

            if (journal.RaiseFor == domainEvent.UserId)
            {
                domainEvents.Raise(new GuestsAdmitted(Guid.NewGuid(), [domainEvent.UserId]));
            }
        }
    }

    /// <summary>
    /// Refuses the saves of the messages of one event while <see cref="Journal.WriteFailures"/> says so.
    /// </summary>
    /// <param name="journal">The journal.</param>
    private sealed class UnwritableOutbox(Journal journal) : SaveChangesInterceptor
    {
        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            if (journal.WriteFailures > 0
                && eventData.Context!.ChangeTracker.Entries<OutboxMessage>().Any(e => e.State == EntityState.Added && string.Equals(e.Entity.Type, journal.UnwritableType, StringComparison.Ordinal)))
            {
                journal.WriteFailures--;
                throw new InvalidOperationException("The outbox cannot be written.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    /// <summary>
    /// A person signed in who sent the request (the reactions act as the system all the same).
    /// </summary>
    private sealed class SomeoneSignedIn : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public string? DisplayName => "Хтось";

        /// <inheritdoc />
        public string? IpAddress => "192.0.2.1";

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
