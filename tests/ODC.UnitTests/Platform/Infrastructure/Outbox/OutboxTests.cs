using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Events;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Platform.Infrastructure.Outbox;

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
    /// The clock of the outbox.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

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
        .AddSingleton<ICurrentUser, Anonymous>()
        .AddSingleton<Journal>()
        .AddScoped<OrganizationContext>()
        .AddScoped<OutboxLedger>()
        .AddScoped<OutboxInterceptor>()
        .AddScoped<OutboxDelivery>()
        .AddScoped<DeliveredMessage>()
        .AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<OutboxDelivery>())
        .AddScoped(provider => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(provider.GetRequiredService<OutboxInterceptor>()).Options))
        .AddScoped<IDomainEventSource>(static provider => provider.GetRequiredService<MasterDbContext>())
        .AddMessaging(typeof(OutboxTests).Assembly)
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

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
        Assert.Equal(4, await InboxAsync(message.Id));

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
        Assert.Equal(3, await InboxAsync(failed.Id));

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
        Assert.Equal(4, await InboxAsync(processed.Id));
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

        // A dead message is not tried again; it is removed after 30 days.
        _time.Advance(TimeSpan.FromDays(29));
        Assert.Equal(1L, (await RoundAsync()).Dead);
        Assert.Equal(1, Log.Entries.Count(static e => e.StartsWith("recorded", StringComparison.Ordinal)));
        _time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(0L, (await RoundAsync()).Dead);
        Assert.Empty(await MessagesAsync());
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
        Assert.Equal(4, await InboxAsync(message.Id));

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

        Assert.Equal(default, await RoundAsync());
        Assert.Empty(Log.Entries);

        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OutboxDispatcher.LockKey})", Token);
        Assert.Equal(1, (await RoundAsync()).Processed);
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
    /// Runs one dispatcher round over the master database in a scope of its own.
    /// </summary>
    /// <returns>The counts of the round.</returns>
    private async Task<OutboxDispatcher.RoundCounts> RoundAsync()
    {
        await using var scope = Provider.CreateAsyncScope();
        var dispatcher = new OutboxDispatcher(Provider.GetRequiredService<IServiceScopeFactory>(), null!, null!, null!, new OutboxStatus(), _time, NullLogger<OutboxDispatcher>.Instance);
        return await dispatcher.DispatchRoundAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<MasterDbContext>(), Token);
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
    internal sealed record Leave(Guid UserId, bool Fail = false, bool FailAfterSave = false, bool RaiseAfterSave = false, bool RolledBack = false) : ICommand<Result>;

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
        /// Gets or sets how many more times <see cref="Flaky"/> fails.
        /// </summary>
        public int FlakyFailures { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether <see cref="Picky"/> cannot be created.
        /// </summary>
        public bool Unbuildable { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether <see cref="Watcher"/> records the message being delivered.
        /// </summary>
        public bool WatchDelivery { get; set; }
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
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Nobody is signed in (the request needs no permission).
    /// </summary>
    private sealed class Anonymous : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => false;

        /// <inheritdoc />
        public Guid? Id => null;

        /// <inheritdoc />
        public string? DisplayName => null;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
