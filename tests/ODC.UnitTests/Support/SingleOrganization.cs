using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.UnitTests.Support;

/// <summary>
/// The work of a person across organizations in the tests: every organization shares one in-memory database, so each
/// read runs once on it, in the organization of the request.
/// </summary>
/// <param name="services">The services of the test.</param>
internal sealed class SingleOrganization(IServiceProvider services) : IAcrossOrganizations
{
    /// <summary>
    /// Gets the organization of the request.
    /// </summary>
    private Organization Here => services.GetRequiredService<OrganizationContext>().Require();

    /// <summary>
    /// Gets the shared database.
    /// </summary>
    private OrganizationDbContext Db => services.GetRequiredService<OrganizationDbContext>();

    /// <inheritdoc />
    public Task<IReadOnlyList<Organization>> GetWorkplacesAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Organization>>([Here]);

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadEachAsync<T>(Guid userId, Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return [new Gathered<T>(Here, await work(Db))];
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadInAsync<T>(Guid userId, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return [new Gathered<T>(Here, await work(services))];
    }

    /// <inheritdoc />
    public Task RunInEachAsync(Guid userId, Func<OrganizationDbContext, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return work(Db);
    }

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadForEachAsync<T>(IReadOnlyCollection<Guid> userIds, Func<OrganizationDbContext, IReadOnlyList<Guid>, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return [new Gathered<T>(Here, await work(Db, [.. userIds]))];
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, Organization>> GetHomesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<Guid, Organization>>(userIds.Distinct().ToDictionary(static id => id, _ => Here));

    /// <inheritdoc />
    public Task<Organization?> GetHomeAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<Organization?>(Here);

    /// <inheritdoc />
    public Task RunInAsync(Organization organization, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return work(services);
    }

    /// <inheritdoc />
    public Task<List<Guid>> FindHoldersAsync(string permission, CancellationToken cancellationToken)
        => Db.GetMemberIdsWithAsync(services.GetRequiredService<Catalog>(), permission, cancellationToken);

    /// <inheritdoc />
    public async Task<List<Gathered<T>>> ReadEveryAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return [new Gathered<T>(Here, await work(Db))];
    }

    /// <inheritdoc />
    public Task<List<Gathered<T>>> ReadEveryCompleteAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken)
        => ReadEveryAsync(work, cancellationToken);
}
