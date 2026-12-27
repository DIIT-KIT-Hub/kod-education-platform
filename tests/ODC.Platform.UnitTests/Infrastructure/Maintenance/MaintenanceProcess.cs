using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.Platform.UnitTests.Infrastructure.Broker;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// One process of the cabinet with the services of the maintenance on a test database: the real audit log, a clock of the
/// test and a record of the live messages.
/// </summary>
internal sealed class MaintenanceProcess : IAsyncDisposable
{
    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The messages to the open pages.
    /// </summary>
    private readonly RecordedLive _live = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceProcess"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="role">What the process does.</param>
    public MaintenanceProcess(PostgresDatabase database, FakeTimeProvider clock, ProcessRole role = ProcessRole.All)
        => _services = new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IProcessRole>(new FixedRole(role))
            .AddSingleton<ILiveMessages>(_live)
            .AddSingleton<ICurrentUser>(new Administrator())
            .AddSingleton(Options.Create(new MaintenanceOptions()))
            .AddSingleton<OdcMetrics>()
            .AddScoped<PendingAudit>()
            .AddScoped<OrganizationContext>()
            .AddScoped<PendingAuditInterceptor>()
            .AddScoped<IAuditLogger, AuditLogger>()
            .AddDbContext<MasterDbContext>((provider, options) => database.UseMaster(options).AddInterceptors(provider.GetRequiredService<PendingAuditInterceptor>()))
            .AddSingleton<MaintenanceState>()
            .AddScoped<MaintenanceAdministration>()
            .AddSingleton<MaintenanceWatchService>()
            .BuildServiceProvider();

    /// <summary>
    /// Gets the account of the administrator.
    /// </summary>
    public static Guid AdministratorId { get; } = Guid.NewGuid();

    /// <summary>
    /// Gets the maintenance as the process knows it.
    /// </summary>
    public MaintenanceState State => _services.GetRequiredService<MaintenanceState>();

    /// <summary>
    /// Gets the watch.
    /// </summary>
    public MaintenanceWatchService Watch => _services.GetRequiredService<MaintenanceWatchService>();

    /// <summary>
    /// Gets how often the open pages were told.
    /// </summary>
    public int Told => _live.Count;

    /// <summary>
    /// Runs one request to the administration in a scope of its own.
    /// </summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="work">The request.</param>
    /// <returns>What the administration answered.</returns>
    public async Task<T> AskAsync<T>(Func<MaintenanceAdministration, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<MaintenanceAdministration>());
    }

    /// <summary>
    /// Reads the audit trail.
    /// </summary>
    /// <returns>The entries in the order they were written.</returns>
    public async Task<List<AuditEntry>> TrailAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await master.AuditEntries.AsNoTracking().OrderBy(static e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads every window.
    /// </summary>
    /// <returns>The windows, oldest first.</returns>
    public async Task<List<MaintenanceWindow>> WindowsAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return await master.MaintenanceWindows.AsNoTracking().OrderBy(static w => w.Id).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services.DisposeAsync();

    /// <summary>
    /// Counts the messages to every open page.
    /// </summary>
    private sealed class RecordedLive : ILiveMessages
    {
        /// <summary>
        /// Gets how many there were.
        /// </summary>
        public int Count { get; private set; }

        /// <inheritdoc />
        public void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments) => Assert.Fail("A maintenance concerns everybody.");

        /// <inheritdoc />
        public void SendToEveryone(string method, params object?[] arguments)
        {
            Assert.Equal("MaintenanceChanged", method);
            Assert.Empty(arguments);
            Count++;
        }
    }

    /// <summary>
    /// The administrator of the platform.
    /// </summary>
    private sealed class Administrator : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id => AdministratorId;

        /// <inheritdoc />
        public string? DisplayName => "Адміністратор";

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
