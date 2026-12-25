using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;

/// <summary>
/// Reads the links in both directions.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="access">Who sees the document.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="links">The rules of the links.</param>
internal sealed class ListDocumentLinksHandler(OrganizationDbContext db, DocumentAccess access, DocumentVisibility visibility, DocumentLinkDesk links)
    : IRequestHandler<ListDocumentLinksQuery, Result<DocumentLinksDto>>
{
    /// <summary>
    /// The most links of a card: any number of documents may be linked to one.
    /// </summary>
    private const int MaxLinks = 200;

    /// <inheritdoc />
    public async Task<Result<DocumentLinksDto>> HandleAsync(ListDocumentLinksQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.DocumentId;
        if (await access.FindAsync(id, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var shown = await links.GetShownAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var items = await shown
            .Where(l => l.FromId == id || l.ToId == id)
            .Join(visible, l => l.FromId == id ? l.ToId : l.FromId, static d => d.Id, (l, d) => new
            {
                l.Id,
                l.Kind,
                IsIncoming = l.ToId == id,
                DocumentId = d.Id,
                d.RegistrationNumber,
                Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                d.Status,
                l.CreatedAt,
            })
            .OrderBy(static l => l.IsIncoming)
            .ThenBy(static l => l.Kind)
            .ThenByDescending(static l => l.CreatedAt)
            .ThenBy(static l => l.Id)
            .Take(MaxLinks)
            .ToListAsync(cancellationToken);
        return new DocumentLinksDto(
            items.ConvertAll(static l => new DocumentLinkDto(l.Id, l.Kind, l.IsIncoming, l.DocumentId, l.RegistrationNumber, l.Title, l.Status)),
            links.CanEdit(reading.Document),
            await ReadDestroyedAsync(id, cancellationToken));
    }

    /// <summary>
    /// Reads the destroyed documents the document was linked with. Nobody is on their routes any more, so only whoever sees
    /// the documents of their unit is told of them.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The destroyed documents.</returns>
    private async Task<List<DestroyedLinkDto>> ReadDestroyedAsync(Guid id, CancellationToken cancellationToken)
    {
        if (visibility.IsGuest)
        {
            return [];
        }

        var destroyed = db.DestroyedDocuments.AsNoTracking();
        if (await visibility.GetUnitScopeAsync(cancellationToken) is { } scope)
        {
            var units = scope.ToList();
            destroyed = destroyed.Where(d => units.Contains(d.OrganizationUnitId));
        }

        var found = await db.DestroyedDocumentLinks.AsNoTracking()
            .Where(l => l.DocumentId == id)
            .Join(destroyed, static l => l.DestroyedDocumentId, static d => d.Id, static (l, d) => new { l.Id, l.Kind, l.IsIncoming, d.RegistrationNumber, d.Title, d.ActId, d.DestroyedAt })
            .Join(db.DestructionActs.AsNoTracking(), static l => l.ActId, static a => a.Id, static (l, a) => new { Link = l, a.Year, a.Number })
            .OrderByDescending(static l => l.Link.DestroyedAt)
            .ThenBy(static l => l.Link.Id)
            .Take(MaxLinks)
            .ToListAsync(cancellationToken);
        return found.ConvertAll(static l => new DestroyedLinkDto(
            l.Link.Id,
            l.Link.Kind,
            l.Link.IsIncoming,
            l.Link.RegistrationNumber,
            l.Link.Title,
            DestructionAct.NameOf(l.Year, l.Number),
            l.Link.DestroyedAt));
    }
}
