using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
        ["SignatureAgeService"] = WorkPlace.Web,
        ["SigningLibraryCheckService"] = WorkPlace.Web,
        ["TrustListRefreshService"] = WorkPlace.Web,
        ["UnscannedUploadsNotice"] = WorkPlace.Web,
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

    /// <summary>
    /// Builds the host with a role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The host; the caller disposes of it.</returns>
    private static RealPipeline Pipeline(ProcessRole role)
        => new(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = role.ToString() });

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
