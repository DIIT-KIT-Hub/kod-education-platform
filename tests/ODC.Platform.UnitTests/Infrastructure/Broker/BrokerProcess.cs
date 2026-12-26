using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Identity;
using ODC.Platform.UnitTests.Infrastructure.Outbox;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// One process of a cabinet divided by a broker, over the test's master database: the request pipeline and the reactions
/// of <see cref="OutboxTests"/> with the outbox its role has.
/// </summary>
internal sealed class BrokerProcess : IAsyncDisposable
{
    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _provider;

    /// <summary>
    /// Initializes a new instance of the <see cref="BrokerProcess"/> class.
    /// </summary>
    /// <param name="database">The throwaway databases.</param>
    /// <param name="role">The role of the process.</param>
    /// <param name="time">The clock.</param>
    /// <param name="journal">What the reactions of every process did.</param>
    /// <param name="broker">The settings of a real broker, if the test has one.</param>
    public BrokerProcess(PostgresDatabase database, ProcessRole role, TimeProvider time, OutboxTests.Journal journal, BrokerOptions? broker = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(time)
            .AddSingleton(journal)
            .AddSingleton<ICurrentUser, SomeoneSignedIn>()
            .AddSingleton<IProcessRole>(new FixedRole(role))
            .AddSingleton(Options.Create(broker ?? new BrokerOptions()))
            .AddSingleton(Options.Create(new OutboxOptions { Delivery = OutboxDeliveryMode.Broker }))
            .AddSingleton<LogThrottle>()
            .AddSingleton<BrokerOutgoing>()
            .AddSingleton<Signals>()
            .AddSingleton<ISignals>(static provider => provider.GetRequiredService<Signals>())
            .AddSingleton<PointerDelivery>()
            .AddSingleton<BrokerService>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OutboxSchedule>()
            .AddSingleton<OutboxGate>()
            .AddScoped<OrganizationContext>()
            .AddScoped<OutboxLedger>()
            .AddScoped<OutboxInterceptor>()
            .AddScoped<OutboxDelivery>()
            .AddScoped<BrokerOutbox>()
            .AddScoped<DeliveredMessage>()
            .AddScoped<PendingAudit>()
            .AddScoped<PendingAuditInterceptor>()
            .AddScoped(provider => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions)
                .AddInterceptors(provider.GetRequiredService<PendingAuditInterceptor>(), provider.GetRequiredService<OutboxInterceptor>())
                .Options))
            .AddScoped<IDomainEventSource>(static provider => provider.GetRequiredService<MasterDbContext>())
            .AddSingleton<IStepUp, ScriptedStepUp>()
            .AddMessaging(typeof(OutboxTests).Assembly);
        if (role == ProcessRole.Worker)
        {
            services.AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<OutboxDelivery>());
        }
        else
        {
            services.AddScoped<IIntegrationEventOutbox>(static provider => provider.GetRequiredService<BrokerOutbox>());
        }

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>
    /// Gets what the process has to tell the broker.
    /// </summary>
    public BrokerOutgoing Outgoing => _provider.GetRequiredService<BrokerOutgoing>();

    /// <summary>
    /// Gets the signals of the process.
    /// </summary>
    public Signals Signals => _provider.GetRequiredService<Signals>();

    /// <summary>
    /// Gets the delivery of pointers.
    /// </summary>
    public PointerDelivery Delivery => _provider.GetRequiredService<PointerDelivery>();

    /// <summary>
    /// Gets the schedule of the dispatcher.
    /// </summary>
    public OutboxSchedule Schedule => _provider.GetRequiredService<OutboxSchedule>();

    /// <summary>
    /// Gets the turns of this process in the databases' outboxes.
    /// </summary>
    public OutboxGate Gate => _provider.GetRequiredService<OutboxGate>();

    /// <summary>
    /// Gets the connection's service.
    /// </summary>
    public BrokerService Connection => _provider.GetRequiredService<BrokerService>();

    /// <summary>
    /// Sends a request through the pipeline.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SendAsync(OutboxTests.Leave request)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IRequestHandler<OutboxTests.Leave, Result>>().HandleAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Runs one round of the dispatcher over the master database.
    /// </summary>
    /// <returns>The messages every handler had.</returns>
    public async Task<int> SweepAsync()
    {
        await using var scope = _provider.CreateAsyncScope();
        var dispatcher = new OutboxDispatcher(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            null!,
            null!,
            null!,
            new OutboxStatus(),
            Schedule,
            _provider.GetRequiredService<OutboxGate>(),
            _provider.GetRequiredService<TimeProvider>(),
            NullLogger<OutboxDispatcher>.Instance);
        var counts = await dispatcher.DispatchRoundAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<MasterDbContext>(), null, true, TestContext.Current.CancellationToken);
        return counts.Processed;
    }

    /// <summary>
    /// Takes the pointers that wait to be published.
    /// </summary>
    /// <returns>The pointers as another process reads them.</returns>
    public List<OutboxPointer> TakePointers()
    {
        var pointers = new List<OutboxPointer>();
        while (Outgoing.Pointers.TryRead(out var message))
        {
            var pointer = OutboxPointer.Read(message.Body);
            Assert.NotNull(pointer);
            Assert.Equal(pointer.Batch.ToString("D"), message.MessageId);
            pointers.Add(pointer);
        }

        return pointers;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    /// <summary>
    /// The person who sends the requests.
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
