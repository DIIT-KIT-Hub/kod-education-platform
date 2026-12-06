using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Access;

namespace ODC.UnitTests.Support;

/// <summary>
/// The permissions of an account in the one organizations' database of the tests.
/// </summary>
/// <param name="resolver">Resolves the permissions in that database.</param>
internal sealed class ResolvedPermissions(IPermissionResolver resolver) : IAccountPermissions
{
    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken) => resolver.GetEffectivePermissionsAsync(userId, cancellationToken);
}
