namespace ODC.Platform.Shared.Access;

/// <summary>
/// Data-level access rules of the current user.
/// </summary>
public interface IAccessScope
{
    /// <summary>
    /// Returns the units of the current user's positions together with all their descendants.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit identifiers.</returns>
    Task<IReadOnlySet<Guid>> GetUnitScopeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the organizations of the current user's positions together with all their units.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit identifiers.</returns>
    Task<IReadOnlySet<Guid>> GetOrganizationScopeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns where an administrative permission of the current user applies (<c>users.*</c>, <c>structure.manage</c>,
    /// <c>news.manage</c>): every organization with <c>administration.all</c>; otherwise the organizations, with all their units,
    /// of the positions whose role grants the permission (of every position when the permission is granted individually).
    /// Nothing when the user does not have the permission.
    /// </summary>
    /// <param name="permission">The permission code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    Task<AdministrationScope> GetAdministrationScopeAsync(string permission, CancellationToken cancellationToken);
}
