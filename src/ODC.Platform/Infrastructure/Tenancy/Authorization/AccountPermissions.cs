using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Access;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Reads the permissions of an account in each of its organizations (their databases, one after another). An
/// organization that is not ready or fails is left out (logged): its permissions are missing from the token until the
/// next refresh, while sign-in and the other organizations keep working.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="organizations">Runs work in an organization.</param>
public sealed class AccountPermissions(IServiceScopeFactory scopes, OrganizationRegistry registry, OrganizationScopes organizations) : IAccountPermissions
{
    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken) => ReadAsync(userId, complete: false, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetCompleteUnionAsync(Guid userId, CancellationToken cancellationToken) => ReadAsync(userId, complete: true, cancellationToken);

    /// <summary>
    /// Reads the union of the permissions.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="complete">Whether an active organization that does not answer fails the read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions.</returns>
    private async Task<IReadOnlySet<string>> ReadAsync(Guid userId, bool complete, CancellationToken cancellationToken)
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

            if (await organizations.TryRunAsync(
                organization,
                services => services.GetRequiredService<IPermissionResolver>().GetEffectivePermissionsAsync(userId, cancellationToken),
                cancellationToken) is (true, { } granted))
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
}
