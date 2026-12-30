using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Reads the permissions of an account in each of its organizations (their databases, one after another). An
/// organization that is not ready or fails is left out (logged): its permissions are missing from the token until the
/// next refresh, while sign-in and the other organizations keep working.
/// For a token one that takes longer than <see cref="PromptLimit"/> is left out as well.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="organizations">Runs work in an organization.</param>
public sealed class AccountPermissions(IServiceScopeFactory scopes, OrganizationRegistry registry, OrganizationScopes organizations) : IAccountPermissions
{
    /// <summary>
    /// How long a token that is being issued waits for one organization.
    /// </summary>
    private static readonly TimeSpan PromptLimit = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken) => ReadAsync(userId, complete: false, limit: null, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetPromptUnionAsync(Guid userId, CancellationToken cancellationToken) => ReadAsync(userId, complete: false, PromptLimit, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetCompleteUnionAsync(Guid userId, CancellationToken cancellationToken) => ReadAsync(userId, complete: true, limit: null, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetUnionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => ReadManyAsync(userIds, complete: false, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetCompleteUnionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => ReadManyAsync(userIds, complete: true, cancellationToken);

    /// <summary>
    /// Reads the unions of the permissions of several accounts.
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="complete">Whether an active organization that does not answer fails the read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions of each account.</returns>
    private async Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> ReadManyAsync(IReadOnlyCollection<Guid> userIds, bool complete, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var unions = userIds.Distinct().ToDictionary(static id => id, static _ => new HashSet<string>(StringComparer.Ordinal));
        if (unions.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlySet<string>>();
        }

        IReadOnlyDictionary<Guid, List<Guid>> members;
        await using (var scope = scopes.CreateAsyncScope())
        {
            members = await scope.ServiceProvider.GetRequiredService<Memberships>().GetMembershipsOfAsync(unions.Keys, cancellationToken);
        }

        // One read per organization for all of its accounts among them.
        foreach (var (organizationId, people) in members)
        {
            if (await registry.FindAsync(organizationId, cancellationToken) is not { } organization)
            {
                continue;
            }

            if (await organizations.TryRunAsync(
                organization,
                services => services.GetRequiredService<IPermissionResolver>().GetEffectivePermissionsAsync(people, cancellationToken),
                cancellationToken) is (true, { } granted))
            {
                foreach (var (id, permissions) in granted)
                {
                    unions[id].UnionWith(permissions);
                }
            }
            else if (complete && organization.IsActive)
            {
                throw new OrganizationUnavailableException();
            }
        }

        return unions.ToDictionary(static u => u.Key, static u => (IReadOnlySet<string>)u.Value);
    }

    /// <summary>
    /// Reads the union of the permissions.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="complete">Whether an active organization that does not answer fails the read.</param>
    /// <param name="limit">How long one organization is waited for, or <see langword="null"/> for as long as its database lets.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions.</returns>
    private async Task<IReadOnlySet<string>> ReadAsync(Guid userId, bool complete, TimeSpan? limit, CancellationToken cancellationToken)
    {
        List<Guid> mine;
        await using (var scope = scopes.CreateAsyncScope())
        {
            mine = await scope.ServiceProvider.GetRequiredService<Memberships>().GetMembershipsAsync(userId, cancellationToken);
        }

        var union = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in mine)
        {
            if (await registry.FindAsync(id, cancellationToken) is not { } organization)
            {
                continue;
            }

            if (await AskAsync(organization, userId, limit, cancellationToken) is { } granted)
            {
                union.UnionWith(granted);
            }
            else if (complete && organization.IsActive)
            {
                throw new OrganizationUnavailableException();
            }
        }

        return union;
    }

    /// <summary>
    /// Reads the permissions of an account in one organization.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="userId">The account.</param>
    /// <param name="limit">How long it is waited for, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions, or <see langword="null"/> when the organization is not ready, failed or took too long.</returns>
    private async Task<IReadOnlySet<string>?> AskAsync(Organization organization, Guid userId, TimeSpan? limit, CancellationToken cancellationToken)
    {
        using var given = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = given.Token;
        var asked = organizations.TryRunAsync(
            organization,
            services => services.GetRequiredService<IPermissionResolver>().GetEffectivePermissionsAsync(userId, token),
            cancellationToken);
        if (limit is not { } longest)
        {
            return (await asked).Value;
        }

        try
        {
            return (await asked.WaitAsync(longest, cancellationToken)).Value;
        }
        catch (TimeoutException)
        {
            // The read is given up and says so in the log as it ends; nobody waits for that: a database that hangs
            // answers a cancellation late too.
            await given.CancelAsync();
            return null;
        }
    }
}
