using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Services;

/// <summary>
/// The routes on which the current user may replace an executor (scoped): of the documents under way that they see in the
/// units where a position of theirs grants <c>documents.manage</c>. A document with annexes is one document here: its main one.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (who holds a permission).</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="accessScope">Where the user manages documents.</param>
internal sealed class ManagedRoutes(OrganizationDbContext db, Catalog catalog, DocumentVisibility visibility, IAccessScope accessScope)
{
    /// <summary>
    /// The documents under way that the user manages, without the annexes, which have the route of their main document.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents.</returns>
    public async Task<IQueryable<Document>> GetDocumentsAsync(CancellationToken cancellationToken)
    {
        var documents = (await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(static d => d.PackageId == null), cancellationToken)).Where(static d => d.Status == DocumentStatus.InSigning);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (scope.Units is not { } managed)
        {
            return documents;
        }

        var units = managed.ToList();
        return documents.Where(d => units.Contains(d.OrganizationUnitId));
    }

    /// <summary>
    /// The undecided steps on those documents and their annexes, of the present stage and of the later ones; one that is only
    /// told of a document is asked for nothing.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The steps.</returns>
    public async Task<IQueryable<DocumentSigner>> GetStepsAsync(CancellationToken cancellationToken)
    {
        var managed = (await GetDocumentsAsync(cancellationToken)).Select(static d => d.Id);
        var documents = db.Documents;
        return db.DocumentSigners.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform)
            .Where(s => documents.Any(d => d.Id == s.DocumentId && managed.Contains(d.PackageId ?? d.Id)));
    }

    /// <summary>
    /// The documents, by their main one, on which a person has an undecided step.
    /// </summary>
    /// <param name="fromId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents.</returns>
    public async Task<IQueryable<Document>> GetDocumentsOfAsync(Guid fromId, CancellationToken cancellationToken)
    {
        var documents = db.Documents;
        return (await GetDocumentsAsync(cancellationToken)).Where(m => documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id)
            && d.Signers.Any(s => s.UserId == fromId && s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform)));
    }

    /// <summary>
    /// Checks both people of a replacement: the first is known here, the second works here.
    /// </summary>
    /// <param name="fromId">Who is replaced.</param>
    /// <param name="toId">Who is asked instead.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckPeopleAsync(Guid fromId, Guid toId, CancellationToken cancellationToken)
    {
        if (fromId == toId)
        {
            return Error.Validation(Texts.T("Оберіть двох різних людей."));
        }

        var isKnown = await db.Members.AsNoTracking().AnyAsync(m => m.Id == fromId, cancellationToken);
        var works = await Staff().AnyAsync(m => m.Id == toId, cancellationToken);
        return isKnown && works ? null : Error.NotFound(Texts.T("Користувача не знайдено."));
    }

    /// <summary>
    /// The people who work in the organization.
    /// </summary>
    /// <returns>The people.</returns>
    public IQueryable<Member> Staff() => db.Members.AsNoTracking().Where(static m => m.IsActive && m.Positions.Any());

    /// <summary>
    /// The roles a person may take on a route.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    public async Task<List<ParticipantRole>> GetRolesOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var allowed = new List<ParticipantRole>();
        foreach (var role in (ParticipantRole[])[ParticipantRole.Sign, ParticipantRole.Seal, ParticipantRole.Approve, ParticipantRole.Acknowledge])
        {
            var holders = await db.GetMembersWithAsync(catalog, DocumentService.PermissionOf(role), cancellationToken);
            if (await holders.AnyAsync(m => m.Id == userId, cancellationToken))
            {
                allowed.Add(role);
            }
        }

        return allowed;
    }
}
