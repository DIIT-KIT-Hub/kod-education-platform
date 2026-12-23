using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Which documents the current user sees (scoped). Someone who works in the organization sees their own, those sent to
/// them for signing (<see cref="SentRoutes"/>: never a draft that only names them, audit finding OBJ-09), and every
/// document with <c>documents.view.all</c>, else those of the organizations where a position of theirs grants
/// <c>documents.view.organization</c> and of the units where one grants <c>documents.view.unit</c> (the platform's
/// <see cref="IAccessScope"/>; audit finding TEN-07). A guest — a person of
/// another organization, or one who left this one — sees only the documents a member sent them for signing, and of a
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
    /// The places on routes whose document reached the signer: it is with its signers (<see cref="Document.IsSent"/>),
    /// or it was sent to them before (a refused document keeps the moment it was sent, so a person put on its route while
    /// it is being corrected waits until it is sent again), or it keeps an annulled signature of theirs, whose evidence
    /// stays theirs to see. A draft, a withdrawn document too, opens to nobody else on its route (audit finding OBJ-09).
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <returns>The places on routes.</returns>
    public static IQueryable<DocumentSigner> SentRoutes(OrganizationDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var documents = db.Set<Document>();
        return db.Set<DocumentSigner>().AsNoTracking().Where(s => documents.Any(d => d.Id == s.DocumentId
            && (d.Status == DocumentStatus.InSigning
                || d.Status == DocumentStatus.Signed
                || d.SubmittedAt >= s.AdmittedAt
                || d.AnnulledSignatures.Any(a => a.UserId == s.UserId))));
    }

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

        // Each permission opens the documents where a position grants it: the head of one nested organization is an
        // ordinary employee of another (audit finding TEN-07).
        var organizations = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.ViewOrganization, cancellationToken);
        return organizations.Units is { } units
            ? units.Union(await accessScope.GetUnitScopeAsync(Permissions.Documents.ViewUnit, cancellationToken)).ToHashSet()
            : null;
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

        var sent = SentRoutes(db).Where(s => s.UserId == userId).Select(static s => s.DocumentId);
        if (scope.Count > 0)
        {
            var units = scope.ToList();
            return query.Where(d => d.AuthorId == userId || sent.Contains(d.Id) || units.Contains(d.OrganizationUnitId));
        }

        return query.Where(d => d.AuthorId == userId || sent.Contains(d.Id));
    }

    /// <summary>
    /// The documents a guest was admitted to: those sent to them for signing by a member who put them on the route after they left the
    /// organization when they once worked there.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="userId">The guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    private async Task<IQueryable<Document>> FilterAdmittedAsync(IQueryable<Document> query, Guid userId, CancellationToken cancellationToken)
    {
        var left = await db.Members.AsNoTracking().Where(m => m.Id == userId).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken);
        var routes = SentRoutes(db).Where(s => s.UserId == userId);
        if (left is { } since)
        {
            routes = routes.Where(s => s.AdmittedAt > since);
        }

        var sent = routes.Select(static s => s.DocumentId);
        return query.Where(d => sent.Contains(d.Id));
    }
}
