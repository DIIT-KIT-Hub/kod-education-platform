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
    /// The unions (<see cref="GetUnionAsync"/>) of several accounts at once: each organization of any of them is asked once
    /// for all of its accounts, and one that does not answer is left out.
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions of each account (an account without organizations holds none).</returns>
    async Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetUnionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var unions = new Dictionary<Guid, IReadOnlySet<string>>();
        foreach (var id in userIds.Distinct())
        {
            unions[id] = await GetUnionAsync(id, cancellationToken);
        }

        return unions;
    }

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

    /// <summary>
    /// The complete unions (<see cref="GetCompleteUnionAsync"/>) of several accounts at once: each organization of any of
    /// them is asked once for all of its accounts (review R2-Q06: an import of many rows must not ask every
    /// organization once per row). The same decisions as one account at a time.
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions of each account (an account without organizations holds none).</returns>
    /// <exception cref="Across.OrganizationUnavailableException">An active organization of an account did not answer.</exception>
    async Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetCompleteUnionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var unions = new Dictionary<Guid, IReadOnlySet<string>>();
        foreach (var id in userIds.Distinct())
        {
            unions[id] = await GetCompleteUnionAsync(id, cancellationToken);
        }

        return unions;
    }
}
