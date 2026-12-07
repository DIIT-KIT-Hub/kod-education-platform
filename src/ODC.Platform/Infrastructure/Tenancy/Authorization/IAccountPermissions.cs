namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// The permissions an account holds in any of its organizations: the union the access token carries (the organization
/// of a request then narrows it, see <see cref="OrganizationPermissions"/>).
/// </summary>
public interface IAccountPermissions
{
    /// <summary>
    /// The union of the permissions of every organization of an account.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions.</returns>
    Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// The union of the permissions of every active organization of an account, for a decision that must not miss any
    /// (may this person manage that account): an organization that does not answer fails it instead of being left out
    /// (review R5-N04).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions.</returns>
    /// <exception cref="Across.OrganizationUnavailableException">An active organization of the account did not answer.</exception>
    Task<IReadOnlySet<string>> GetCompleteUnionAsync(Guid userId, CancellationToken cancellationToken) => GetUnionAsync(userId, cancellationToken);
}
