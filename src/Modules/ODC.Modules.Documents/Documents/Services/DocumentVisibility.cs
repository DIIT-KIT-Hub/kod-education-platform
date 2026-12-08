using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Which documents the current user sees (scoped). Someone who works in the organization sees their own, those they
/// sign, and those of the units of the widest of <c>documents.view.all</c>, <c>documents.view.organization</c> and
/// <c>documents.view.unit</c> (the units come from the platform's <see cref="IAccessScope"/>). A guest — a person of
/// another organization, or one who left this one — sees only the documents a member put them on the route of, and of a
/// former member only since they left (<see cref="DocumentSigner.AdmittedAt"/> after <c>Member.LeftAt</c>): never what
/// they authored or signed while they worked there (review R2-T01).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The units and organizations of the user's positions.</param>
/// <param name="organization">Why the user acts in the organization (a member or a guest).</param>
/// <param name="db">The organization's database (when a guest left it).</param>
internal sealed class DocumentVisibility(ICurrentUser currentUser, IAccessScope accessScope, OrganizationContext organization, OrganizationDbContext db)
{
    /// <summary>
    /// Gets a value indicating whether the current user acts in the organization as a guest (a participant from
    /// elsewhere or a former member): only an admission shows them a document.
    /// </summary>
    public bool IsGuest => organization.Access == OrganizationAccess.Guest;

    /// <summary>
    /// Returns the units whose documents the current user may see beyond own documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units, or <see langword="null"/> for every document.</returns>
    public async Task<IReadOnlySet<Guid>?> GetUnitScopeAsync(CancellationToken cancellationToken)
    {
        if (IsGuest)
        {
            return new HashSet<Guid>();
        }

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

        if (IsGuest)
        {
            return await FilterAdmittedAsync(query, userId, cancellationToken);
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

    /// <summary>
    /// The documents a guest was admitted to: those a member put them on the route of, after they left the
    /// organization when they once worked there.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="userId">The guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    private async Task<IQueryable<Document>> FilterAdmittedAsync(IQueryable<Document> query, Guid userId, CancellationToken cancellationToken)
    {
        var left = await db.Members.AsNoTracking().Where(m => m.Id == userId).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken);
        if (left is not { } since)
        {
            return query.Where(d => d.Signers.Any(s => s.UserId == userId));
        }

        return query.Where(d => d.Signers.Any(s => s.UserId == userId && s.AdmittedAt > since));
    }
}
