using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// Gathers a person's own work from every organization they work in or take part in (memberships and participations;
/// for a platform administrator not every organization, only those): notifications, documents waiting for their
/// signature, chats. The organization of the request comes first even when it is neither. Each organization is read in a
/// scope of its own, a few at once (<see cref="Parallelism"/>), and the results keep the order of the organizations. An
/// organization that is not ready or fails is left out (logged): the answer is partial, never an error — except
/// <see cref="ReadEveryCompleteAsync{T}"/> and <see cref="ReadEveryEvenSuspendedAsync{T}"/>, which decide on every
/// organization or on none.
/// </summary>
/// <param name="workplaces">The organizations of people.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="context">The organization of the request.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="cache">The access cache.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="admin">Opens the database of a suspended organization as its owner.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AcrossOrganizations(
    Workplaces workplaces,
    OrganizationScopes scopes,
    OrganizationContext context,
    OrganizationRegistry registry,
    AccessCache cache,
    OrganizationSchema schema,
    OrganizationDatabaseAdmin admin,
    ILogger<AcrossOrganizations> logger) : IAcrossOrganizations
{
    /// <summary>
    /// How many organizations are read at once (each one takes a connection of its own pool).
    /// </summary>
    public const int Parallelism = 4;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Organization>> GetWorkplacesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var places = (await workplaces.GetWorkplacesAsync(userId, platform: false, cancellationToken)).Select(static p => p.Organization).ToList();
        if (context.Current is { } here)
        {
            places.RemoveAll(o => o.Id == here.Id);
            places.Insert(0, here);
        }

        return places;
    }

    /// <inheritdoc />
    public Task<List<Gathered<T>>> ReadEachAsync<T>(Guid userId, Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return ReadInAsync(userId, services => work(services.GetRequiredService<OrganizationDbContext>()), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadInAsync<T>(Guid userId, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return await RunInEachOfAsync(await GetWorkplacesAsync(userId, cancellationToken), work, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadForEachAsync<T>(IReadOnlyCollection<Guid> userIds, Func<OrganizationDbContext, IReadOnlyList<Guid>, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(work);
        var people = new Dictionary<Guid, (Organization Organization, List<Guid> People)>();
        if (context.Current is { } here)
        {
            people[here.Id] = (here, [.. userIds.Distinct()]);
        }

        foreach (var (user, places) in await workplaces.GetWorkplacesOfAsync(userIds, cancellationToken))
        {
            foreach (var place in places)
            {
                if (!people.TryGetValue(place.Id, out var group))
                {
                    group = (place, []);
                    people[place.Id] = group;
                }

                if (!group.People.Contains(user))
                {
                    group.People.Add(user);
                }
            }
        }

        return await RunInEachOfAsync(
            [.. people.Values.Select(static g => g.Organization)],
            services => work(services.GetRequiredService<OrganizationDbContext>(), people[services.GetRequiredService<OrganizationContext>().Require().Id].People),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Organization>>> GetWorkplacesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => workplaces.GetWorkplacesOfAsync(userIds, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, Organization>> GetHomesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => (await workplaces.GetWorkplacesOfAsync(userIds, cancellationToken)).ToDictionary(static p => p.Key, static p => p.Value[0]);

    /// <inheritdoc />
    public async Task RunInEachAsync(Guid userId, Func<OrganizationDbContext, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        await RunInEachOfAsync(
            await GetWorkplacesAsync(userId, cancellationToken),
            async services =>
            {
                await work(services.GetRequiredService<OrganizationDbContext>());
                return true;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Organization?> GetHomeAsync(Guid userId, CancellationToken cancellationToken)
        => await workplaces.GetWorkplacesAsync(userId, platform: false, cancellationToken) is { Count: > 0 } places ? places[0].Organization : null;

    /// <inheritdoc />
    public Task RunInAsync(Organization organization, Func<IServiceProvider, Task> work) => scopes.RunAsync(organization, work);

    /// <inheritdoc />
    public Task<List<Guid>> FindHoldersAsync(string permission, CancellationToken cancellationToken)
        => cache.GetAsync($"holders:{permission}", async () =>
        {
            var found = await RunInEachOfAsync(
                await registry.GetAllAsync(cancellationToken),
                services => services.GetRequiredService<OrganizationDbContext>().GetMemberIdsWithAsync(services.GetRequiredService<Catalog>(), permission, cancellationToken),
                cancellationToken);
            return found.SelectMany(static f => f.Value).Distinct().ToList();
        });

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadEveryAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return await RunInEachOfAsync(await registry.GetAllAsync(cancellationToken), services => work(services.GetRequiredService<OrganizationDbContext>()), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadEveryCompleteAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var active = (await registry.GetAllAsync(cancellationToken)).Where(static o => o.IsActive).ToList();
        var result = await RunInEachOfAsync(active, services => work(services.GetRequiredService<OrganizationDbContext>()), cancellationToken);
        return result.Count == active.Count
            ? result
            : throw new OrganizationUnavailableException("An organization did not answer a decision that needs every organization.");
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadEveryEvenSuspendedAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        // Another server may have created, suspended or resumed one within the minute the registry is remembered.
        registry.InvalidateHere();
        var result = await ReadEveryCompleteAsync(work, cancellationToken);
        foreach (var organization in (await registry.GetAllAsync(cancellationToken)).Where(static o => o.State == OrganizationState.Suspended))
        {
            try
            {
                await using var db = admin.OwnerContext(organization);
                result.Add(new Gathered<T>(organization, await work(db)));
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogSuspendedUnreadable(logger, organization.Code, exception);
                throw new OrganizationUnavailableException("A suspended organization could not be read for a decision that needs every organization.", exception);
            }
        }

        return result;
    }

    /// <inheritdoc />
    public Task<(bool Done, T? Value)> TryReadAsync<T>(Organization organization, Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return scopes.TryRunAsync(organization, services => work(services.GetRequiredService<OrganizationDbContext>()), cancellationToken);
    }

    /// <summary>
    /// Logs a suspended organization whose database could not be read as its owner.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The suspended organization {Code} could not be read for a decision that needs every organization")]
    private static partial void LogSuspendedUnreadable(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Runs work in the ready ones of some organizations, a few at once, leaving out those that are not ready or fail.
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="organizations">The organizations, in the order of the results.</param>
    /// <param name="work">The work, given the organization's services.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results of the organizations that answered, in their order.</returns>
    private async Task<List<Gathered<T>>> RunInEachOfAsync<T>(IReadOnlyList<Organization> organizations, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        var ready = organizations.Where(schema.IsReady).ToList();
        var answers = new (bool Done, T? Value)[ready.Count];
        await Parallel.ForAsync(
            0,
            ready.Count,
            new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
            async (index, _) => answers[index] = await scopes.TryRunAsync(ready[index], work, cancellationToken));
        return [.. ready.Select((organization, index) => (organization, answers[index])).Where(static a => a.Item2.Done).Select(static a => new Gathered<T>(a.organization, a.Item2.Value!))];
    }
}
