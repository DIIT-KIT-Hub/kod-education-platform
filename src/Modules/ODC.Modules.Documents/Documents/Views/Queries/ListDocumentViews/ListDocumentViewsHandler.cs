using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Views.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;

/// <summary>
/// Reads the views.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="access">Who sees the document.</param>
/// <param name="desk">Who manages the document.</param>
internal sealed class ListDocumentViewsHandler(OrganizationDbContext db, PositionDirectory directory, DocumentAccess access, DocumentService desk)
    : IRequestHandler<ListDocumentViewsQuery, Result<DocumentViewsDto>>
{
    /// <summary>
    /// How many people are listed.
    /// </summary>
    private const int MaxPeople = 100;

    /// <inheritdoc />
    public async Task<Result<DocumentViewsDto>> HandleAsync(ListDocumentViewsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (await access.FindAsync(id, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        if (!await desk.MayManageAsync(reading.Document, cancellationToken))
        {
            return Error.Forbidden();
        }

        var views = db.DocumentViews.AsNoTracking().Where(v => v.DocumentId == id);
        var total = await views.CountAsync(cancellationToken);
        var rows = await views
            .OrderByDescending(static v => v.LastViewedAt ?? v.LastDownloadedAt)
            .ThenBy(static v => v.MemberId)
            .Take(MaxPeople)
            .Join(db.Members, static v => v.MemberId, static m => m.Id, static (v, m) => new
            {
                m.Id,
                Name = m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty),
                m.PhotoId,
                v.FirstViewedAt,
                v.LastViewedAt,
                v.ViewCount,
                v.LastDownloadedAt,
                v.DownloadCount,
            })
            .ToListAsync(cancellationToken);
        var positions = await directory.GetPrimaryAsync(rows.Select(static r => r.Id), cancellationToken);

        var author = reading.Document.AuthorId;
        var opened = views.Where(static v => v.FirstViewedAt != null).Select(static v => v.MemberId);
        var addressees = DocumentVisibility.SentRoutes(db).Where(s => s.DocumentId == id && s.UserId != author && !opened.Contains(s.UserId)).Select(static s => s.UserId);
        var waiting = await db.Members.AsNoTracking()
            .Where(m => addressees.Contains(m.Id))
            .OrderBy(static m => m.LastName).ThenBy(static m => m.FirstName).ThenBy(static m => m.Id)
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToListAsync(cancellationToken);

        var people = rows
            .OrderByDescending(static r => r.LastViewedAt ?? r.LastDownloadedAt)
            .Select(r => new DocumentViewDto(
                new UserRefDto(r.Id, r.Name, r.PhotoId),
                positions.GetValueOrDefault(r.Id)?.InUnit,
                r.FirstViewedAt,
                r.LastViewedAt,
                r.ViewCount,
                r.LastDownloadedAt,
                r.DownloadCount))
            .ToList();
        return new DocumentViewsDto(people, total, waiting);
    }
}
