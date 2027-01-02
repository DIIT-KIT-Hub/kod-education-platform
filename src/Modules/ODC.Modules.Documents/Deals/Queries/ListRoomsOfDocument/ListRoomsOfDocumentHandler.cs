using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;

/// <summary>
/// Reads the rooms of the main document.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="access">Who sees the document.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
internal sealed class ListRoomsOfDocumentHandler(OrganizationDbContext db, DocumentAccess access, DealRoomDesk desk, DealRoomPapers papers)
    : IRequestHandler<ListRoomsOfDocumentQuery, Result<IReadOnlyList<DocumentDealRoomDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DocumentDealRoomDto>>> HandleAsync(ListRoomsOfDocumentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.FindAsync(request.DocumentId, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var main = reading.Document.PackageId ?? reading.Document.Id;
        var rooms = db.Set<DealRoom>().AsNoTracking();
        var opened = (await desk.FilterVisibleAsync(rooms, cancellationToken)).Select(static r => r.Id);
        var told = await papers.ManagesAsync(main, cancellationToken) ? rooms : rooms.Where(r => opened.Contains(r.Id));
        var items = await db.Set<DealRoomDocument>().AsNoTracking()
            .Where(d => d.DocumentId == main)
            .Join(told, static d => d.RoomId, static r => r.Id, (d, r) => new { Row = d, Room = r, CanOpen = opened.Contains(r.Id) })
            .OrderByDescending(static x => x.Row.AddedAt)
            .ThenBy(static x => x.Room.Id)
            .Select(static x => new DocumentDealRoomDto(x.Room.Id, x.Room.Name, x.Room.State, x.Row.AddedAt, x.Row.ShowsDraft, x.CanOpen))
            .ToListAsync(cancellationToken);
        return Result<IReadOnlyList<DocumentDealRoomDto>>.Success(items);
    }
}
