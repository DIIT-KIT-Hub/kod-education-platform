namespace ODC.Platform.Shared.Access;

/// <summary>
/// Data-level access rules of the current user.
/// </summary>
public interface IAccessScope
{
    /// <summary>
    /// Returns the units, with all their descendants, of the current user's positions whose role grants a permission (of
    /// every position when the permission is granted individually). Nothing when the user does not have the permission.
    /// </summary>
    /// <param name="permission">The permission code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit identifiers.</returns>
    Task<IReadOnlySet<Guid>> GetUnitScopeAsync(string permission, CancellationToken cancellationToken);

    /// <summary>
    /// Returns where a permission of the current user that reaches a whole organization applies (<c>users.*</c>,
    /// <c>structure.manage</c>, <c>documents.view.organization</c>, <c>documents.manage</c>): every organization with
    /// <c>administration.all</c>; otherwise the organizations, with all their units, of the positions whose role grants the
    /// permission (of every position when the permission is granted individually). Nested organizations share a database,
    /// so what a person holds in one of them says nothing about another they also work in (audit finding TEN-07).
    /// Nothing when the user does not have the permission.
    /// </summary>
    /// <param name="permission">The permission code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    Task<AdministrationScope> GetAdministrationScopeAsync(string permission, CancellationToken cancellationToken);
}
