using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Services;

/// <summary>
/// The rules of the links between documents (scoped): the author changes them while the document may be changed, like its
/// title, and whoever opens a card is told only of the linked documents they see.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="visibility">Which documents the user sees and why.</param>
internal sealed class DocumentLinkDesk(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility)
{
    /// <summary>
    /// The lock of the limit of the links made from a document (<see cref="CountLimits"/>, whose owner is the document), for
    /// everything that adds one for a person.
    /// </summary>
    public const string LimitLock = "document-links";

    /// <summary>
    /// Whether the current user may change the links of a document they see.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>Whether they may.</returns>
    public bool CanEdit(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return !visibility.IsGuest && document.AuthorId == currentUser.Id && currentUser.Has(Permissions.Documents.Create) && document.CanBeLinked;
    }

    /// <summary>
    /// Finds a document whose links the current user may change now.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document (not tracked), or the refusal.</returns>
    public async Task<Result<Document>> FindToChangeAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (visibility.IsGuest || document.AuthorId != currentUser.Id || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Змінювати документ може лише його автор."));
        }

        return document.CanBeLinked
            ? document
            : Error.Conflict(Texts.T("Змінювати можна лише чернетку або відхилений документ."));
    }

    /// <summary>
    /// The links the current user may be told of, as far as the document they were made from decides it. Those its author
    /// added while correcting it wait, for whoever sees it only as it was sent, until it is sent again (the rule of
    /// <see cref="DocumentVisibility.FindShownVersionAsync"/>). The linked documents themselves are the caller's to check.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The links.</returns>
    public async Task<IQueryable<DocumentLink>> GetShownAsync(CancellationToken cancellationToken)
    {
        var links = db.DocumentLinks.AsNoTracking();
        var scope = await visibility.GetUnitScopeAsync(cancellationToken);
        if (scope is null)
        {
            return links;
        }

        var units = scope.ToList();
        var author = visibility.IsGuest ? null : currentUser.Id;
        var documents = db.Documents.AsNoTracking();
        return links.Where(l => documents.Any(d => d.Id == l.FromId
            && (d.AuthorId == author
                || units.Contains(d.OrganizationUnitId)
                || d.Status == DocumentStatus.InSigning
                || d.Status == DocumentStatus.Signed
                || d.Status == DocumentStatus.Approved
                || d.ArchivedFrom == DocumentStatus.Signed
                || d.ArchivedFrom == DocumentStatus.Approved
                || d.AnnulledAt != null
                || l.CreatedAt <= d.SubmittedAt)));
    }
}
