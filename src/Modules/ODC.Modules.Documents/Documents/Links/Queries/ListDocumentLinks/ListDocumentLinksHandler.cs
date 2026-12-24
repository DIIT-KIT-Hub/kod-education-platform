using Microsoft.EntityFrameworkCore;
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
            links.CanEdit(reading.Document));
    }
}
