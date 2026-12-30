using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// Gathers a person's own work from every organization they work in or take part in (see
/// <see cref="AcrossOrganizations"/>).
/// </summary>
public interface IAcrossOrganizations
{
    /// <summary>
    /// The organizations of a person's own work, the request's first.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    Task<IReadOnlyList<Organization>> GetWorkplacesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a read in every organization of a person's own work.
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="userId">The person.</param>
    /// <param name="work">The read, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations, the request's first.</returns>
    Task<List<Gathered<T>>> ReadEachAsync<T>(Guid userId, Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs one read in every organization where any of several people works or takes part (and in the request's
    /// organization), given the people of that organization: one pass per organization, whatever the number of people
    /// (the unread counts of everyone a notification reached).
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="userIds">The people.</param>
    /// <param name="work">The read, given the organization's database and its people among them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations.</returns>
    Task<List<Gathered<T>>> ReadForEachAsync<T>(IReadOnlyCollection<Guid> userIds, Func<OrganizationDbContext, IReadOnlyList<Guid>, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// The organizations of several people's own work, read at once, whether or not they answer: what
    /// <see cref="ReadForEachAsync{T}"/> left out shows by comparing.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The active organizations of each person who has one.</returns>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Organization>>> GetWorkplacesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// The organization each of several people belongs to first (see <see cref="GetHomeAsync"/>), read at once.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The home of each person who has one.</returns>
    Task<IReadOnlyDictionary<Guid, Organization>> GetHomesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Runs work with the services of every organization of a person's own work (each in a scope with that organization
    /// entered: handlers and helpers of the organization's side work as in a request there).
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="userId">The person.</param>
    /// <param name="work">The work, given the services of the organization's scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations, the request's first.</returns>
    Task<List<Gathered<T>>> ReadInAsync<T>(Guid userId, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a change in every organization of a person's own work.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="work">The change, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task RunInEachAsync(Guid userId, Func<OrganizationDbContext, Task> work, CancellationToken cancellationToken);

    /// <summary>
    /// The organization a person belongs to first: the default one (earliest membership), else the first they take
    /// part in; null for a person with neither.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or null.</returns>
    Task<Organization?> GetHomeAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Runs work in another organization (a scope of its own with that organization entered).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="work">The work, given the services of the scope.</param>
    /// <returns>A task.</returns>
    Task RunInAsync(Organization organization, Func<IServiceProvider, Task> work);

    /// <summary>
    /// The active people who hold a permission in any organization (e.g. the handlers of requests to the platform
    /// support: <c>tickets.manage</c>), read again a minute after the last time.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    Task<List<Guid>> FindHoldersAsync(string permission, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a read in every ready organization (the platform's figures: how many people hold a role, how many units
    /// have a type); one that is not ready or fails is left out.
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="work">The read, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations.</returns>
    Task<List<Gathered<T>>> ReadEveryAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs work in every active organization that needs all of them (removing what points at something deleted).
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="work">The work, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations.</returns>
    /// <exception cref="OrganizationUnavailableException">An active organization is not ready or failed.</exception>
    Task<List<Gathered<T>>> ReadEveryCompleteAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a read in every organization that has a structure, for a decision on what they all share (whether a role or a
    /// unit type is still used anywhere): the active ones as <see cref="ReadEveryCompleteAsync{T}"/> does, and the suspended
    /// ones too, whose people and units come back with the resumption (audit finding TEN-06) — a suspended one is read as
    /// the owner of its database, since its application role may not sign in. The work only reads.
    /// </summary>
    /// <typeparam name="T">The result of one organization.</typeparam>
    /// <param name="work">The read, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations.</returns>
    /// <exception cref="OrganizationUnavailableException">An active organization is not ready or failed, or a suspended one
    /// could not be read.</exception>
    Task<List<Gathered<T>>> ReadEveryEvenSuspendedAsync<T>(Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a read in one organization when it is ready (active, with the latest schema), for a decision that goes through
    /// the organizations one by one and stops as soon as it knows the answer.
    /// </summary>
    /// <typeparam name="T">The result.</typeparam>
    /// <param name="organization">The organization.</param>
    /// <param name="work">The read, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the organization answered, and its answer.</returns>
    Task<(bool Done, T? Value)> TryReadAsync<T>(Organization organization, Func<OrganizationDbContext, Task<T>> work, CancellationToken cancellationToken);
}
