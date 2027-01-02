using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Modules;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// Every background service of the server has one place (<see cref="BackgroundWork"/>), and the processes of a split cabinet
/// (<c>Hosting:Role</c>) do together exactly what one process does alone: nothing is left out and nothing of the worker's
/// runs in a process that answers requests. What may be registered at all is the compiler's work (<c>src/BannedSymbols.txt</c>).
/// </summary>
public sealed class BackgroundWorkTests
{
    /// <summary>
    /// The services outside the worker, with the reason in the documentation of each: a new one here is a decision.
    /// </summary>
    private static readonly Dictionary<string, WorkPlace> OutsideTheWorker = new(StringComparer.Ordinal)
    {
        ["ConversionCheckService"] = WorkPlace.Web,
        ["DeferredOrganizationsService"] = WorkPlace.Every,
        ["JwtKeyMonitor"] = WorkPlace.Auth,
        ["LiveSignInCheckService"] = WorkPlace.Web,
        ["MaintenanceWatchService"] = WorkPlace.Every,
        ["SignatureAgeService"] = WorkPlace.Web,
        ["SigningLibraryCheckService"] = WorkPlace.Web,
        ["TrustListRefreshService"] = WorkPlace.Web,
        ["UnscannedUploadsNotice"] = WorkPlace.Web,
        ["WordFormsWarmup"] = WorkPlace.Web,
    };

    /// <summary>
    /// The services that go on during a maintenance (ADR 0011), each with its reason; every other one pauses. A new one here is
    /// a decision.
    /// </summary>
    private static readonly Dictionary<string, string> GoOn = new(StringComparer.Ordinal)
    {
        ["AuditCheckpointService"] = "The trail is verified and sealed whatever the cabinet does.",
        ["BackupService"] = "A backup during a maintenance is wanted most of all.",
        ["BrokerService"] = "It carries the signals, the one of the maintenance among them.",
        ["ConversionCheckService"] = "It only watches the health of the conversion.",
        ["DeferredOrganizationsService"] = "It prepares what this process could not at its start.",
        ["JwtKeyMonitor"] = "It only watches the signing key.",
        ["LiveSignInCheckService"] = "An ended sign-in loses its connections at once.",
        ["MaintenanceWatchService"] = "It is what ends the maintenance here.",
        ["MemberRepairService"] = "It finishes what a change before the maintenance began.",
        ["OrganizationCreationService"] = "It finishes a creation or a deletion under way.",
        ["OutboxDispatcher"] = "It delivers what changes before the maintenance raised.",
        ["SignInGuardCleanupService"] = "People sign in meanwhile.",
        ["SignatureAgeService"] = "It only watches the scanner's signatures.",
        ["SigningLibraryCheckService"] = "It only watches the signing library.",
        ["SmtpEmailSender"] = "The codes of a sign-in and the notices of the maintenance leave by it.",
        ["StorageClaimService"] = "The cabinet still holds its object storage: a restore elsewhere must see it.",
        ["TrustListRefreshService"] = "The trust list stays current, whoever signs next.",
        ["UnscannedUploadsNotice"] = "It says one line at the start.",
        ["WebhookDeliveryService"] = "It delivers what was queued before the maintenance.",
        ["WordFormsWarmup"] = "It only reads the dictionary of the search into memory at the start.",
    };

    [Theory]
    [InlineData(ProcessRole.All)]
    [InlineData(ProcessRole.Web)]
    [InlineData(ProcessRole.Auth)]
    [InlineData(ProcessRole.Worker)]
    public async Task Every_background_service_has_one_place_and_runs_where_it_says(ProcessRole role)
    {
        await using var pipeline = Pipeline(role);
        var placements = Placements(pipeline);
        var expected = placements.Where(p => RunsIn(p.Place, role)).Select(static p => p.Service.Name).Order(StringComparer.Ordinal);

        Assert.NotEmpty(placements);
        Assert.Equal(placements.Count, placements.DistinctBy(static p => p.Service).Count());
        Assert.Equal(expected, Running(pipeline));
    }

    [Fact]
    public async Task Every_role_knows_the_same_table_and_only_the_named_services_run_outside_the_worker()
    {
        await using var all = Pipeline(ProcessRole.All);
        await using var web = Pipeline(ProcessRole.Web);
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var worker = Pipeline(ProcessRole.Worker);
        var table = Placements(all);

        Assert.Equal(table, Placements(web));
        Assert.Equal(table, Placements(auth));
        Assert.Equal(table, Placements(worker));
        Assert.Equal(
            OutsideTheWorker.OrderBy(static p => p.Key, StringComparer.Ordinal),
            table.Where(static p => p.Place != WorkPlace.Worker).Select(static p => KeyValuePair.Create(p.Service.Name, p.Place)).OrderBy(static p => p.Key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_processes_of_a_split_cabinet_do_together_what_one_process_does()
    {
        await using var all = Pipeline(ProcessRole.All);
        await using var web = Pipeline(ProcessRole.Web);
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var worker = Pipeline(ProcessRole.Worker);
        var every = Placements(all).Where(static p => p.Place == WorkPlace.Every).Select(static p => p.Service.Name).Order(StringComparer.Ordinal);

        Assert.Equal(Placements(all).Select(static p => p.Service.Name).Order(StringComparer.Ordinal), Running(all));
        Assert.Equal(Running(all), Running(web).Union(Running(auth), StringComparer.Ordinal).Union(Running(worker), StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Equal(every, Running(web).Intersect(Running(worker), StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Equal(every, Running(web).Intersect(Running(auth), StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Equal(every, Running(auth).Intersect(Running(worker), StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Only_the_named_services_go_on_during_a_maintenance()
    {
        await using var all = Pipeline(ProcessRole.All, withBroker: true);

        Assert.Equal(
            GoOn.Keys.Order(StringComparer.Ordinal),
            Placements(all).Where(static p => p.Maintenance == DuringMaintenance.Continues).Select(static p => p.Service.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_service_takes_the_pause_exactly_when_it_waits_during_a_maintenance()
    {
        await using var all = Pipeline(ProcessRole.All, withBroker: true);

        // That it awaits the pause before each round is in its code; a pause nobody took could not be awaited at all.
        var wrong = Placements(all)
            .Where(static p => TakesPause(p.Service) != (p.Maintenance == DuringMaintenance.Pauses))
            .Select(static p => $"{p.Service.Name}: {p.Maintenance}");

        Assert.Empty(wrong);
    }

    /// <summary>
    /// Builds the host with a role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="withBroker">Whether a broker is configured (nobody connects to it: the host is not started).</param>
    /// <returns>The host; the caller disposes of it.</returns>
    private static RealPipeline Pipeline(ProcessRole role, bool withBroker = false)
        => new(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = role.ToString(), [BrokerOptions.HostKey] = withBroker ? "broker.test" : string.Empty });

    /// <summary>
    /// Whether a service has the pause of the maintenance among the parameters of a constructor.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    private static bool TakesPause(Type service)
        => service.GetConstructors().Any(static c => c.GetParameters().Any(static p => p.ParameterType == typeof(MaintenancePause)));

    /// <summary>
    /// Lists the places the services were given.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>The table.</returns>
    private static List<BackgroundWorkPlacement> Placements(RealPipeline pipeline)
        => [.. pipeline.Registrations.Where(static d => d.ServiceType == typeof(BackgroundWorkPlacement)).Select(static d => (BackgroundWorkPlacement)d.ImplementationInstance!)];

    /// <summary>
    /// Lists the server's own hosted services of a host, by name.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>The names in order; one registered twice stands twice.</returns>
    private static List<string> Running(RealPipeline pipeline)
        =>
        [
            .. pipeline.Registrations
                .Where(static d => d.ServiceType == typeof(IHostedService))
                .Select(ImplementationOf)
                .Where(static t => ServerAssemblies.All.Contains(t.Assembly))
                .Select(static t => t.Name)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>
    /// Finds the class behind a registration; of a factory the type it is declared to return.
    /// </summary>
    /// <param name="descriptor">The registration.</param>
    /// <returns>The type.</returns>
    private static Type ImplementationOf(ServiceDescriptor descriptor)
        => descriptor.ImplementationType
            ?? descriptor.ImplementationInstance?.GetType()
            ?? descriptor.ImplementationFactory!.GetType().GenericTypeArguments[1];

    /// <summary>
    /// Whether a place belongs to a role, written out apart from the code under test.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="role">The role.</param>
    /// <returns><see langword="true"/> when its services run there.</returns>
    private static bool RunsIn(WorkPlace place, ProcessRole role)
        => role == ProcessRole.All || place == WorkPlace.Every || string.Equals(place.ToString(), role.ToString(), StringComparison.Ordinal);
}
