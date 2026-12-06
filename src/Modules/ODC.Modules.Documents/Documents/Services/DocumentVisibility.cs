using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Which documents the current user sees (scoped): their own, those they sign, and those of the units of the widest of
/// <c>documents.view.all</c>, <c>documents.view.organization</c> and <c>documents.view.unit</c> (the units come from the
/// platform's <see cref="IAccessScope"/>).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The units and organizations of the user's positions.</param>
internal sealed class DocumentVisibility(ICurrentUser currentUser, IAccessScope accessScope)
{
    /// <summary>
    /// Returns the units whose documents the current user may see beyond own documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units, or <see langword="null"/> for every document.</returns>
    public async Task<IReadOnlySet<Guid>?> GetUnitScopeAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Has(Permissions.Documents.ViewAll))
        {
            return null;
        }

        if (currentUser.Has(Permissions.Documents.ViewOrganization))
        {
            return await accessScope.GetOrganizationScopeAsync(cancellationToken);
        }

        return currentUser.Has(Permissions.Documents.ViewUnit)
            ? await accessScope.GetUnitScopeAsync(cancellationToken)
            : new HashSet<Guid>();
    }

    /// <summary>
    /// Restricts a document query to the documents visible to the current user.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    public async Task<IQueryable<Document>> FilterVisibleAsync(IQueryable<Document> query, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return query.Where(static _ => false);
        }

        var scope = await GetUnitScopeAsync(cancellationToken);
        if (scope is null)
        {
            return query;
        }

        if (scope.Count > 0)
        {
            var units = scope.ToList();
            return query.Where(d =>
                d.AuthorId == userId
                || d.Signers.Any(s => s.UserId == userId)
                || units.Contains(d.OrganizationUnitId));
        }

        return query.Where(d => d.AuthorId == userId || d.Signers.Any(s => s.UserId == userId));
    }
}
