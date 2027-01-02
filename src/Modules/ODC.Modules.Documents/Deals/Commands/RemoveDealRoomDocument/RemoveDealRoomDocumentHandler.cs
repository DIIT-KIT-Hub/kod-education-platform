using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;

/// <summary>
/// Deletes the row of the document, and with it the ground the members saw the document on.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RemoveDealRoomDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DealRoomDesk desk, DealRoomPapers papers, IAuditLogger audit)
    : IRequestHandler<RemoveDealRoomDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveDealRoomDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await desk.ChangeAsync(
            DealRoomPapers.DocumentsLock,
            request.RoomId,
            async ct =>
            {
                // Whoever manages the document takes it out of a room they are not in, too: it is theirs to show.
                var found = await desk.FindAsync(request.RoomId, ct);
                if (found.Value?.MayLead != true && !await papers.ManagesAsync(request.DocumentId, ct))
                {
                    return found.IsSuccess ? DealRoomDesk.CannotLead() : found.Error;
                }

                var held = await db.DealRoomDocuments.FirstOrDefaultAsync(d => d.RoomId == request.RoomId && d.DocumentId == request.DocumentId, ct);
                if (held is null)
                {
                    return found.IsSuccess ? DealRoomPapers.NotInRoom() : found.Error;
                }

                var name = await db.DealRooms.Where(r => r.Id == request.RoomId).Select(static r => r.Name).FirstAsync(ct);
                var number = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Where(d => d.Id == request.DocumentId).Select(static d => d.RegistrationNumber).FirstOrDefaultAsync(ct);
                await papers.WithholdAsync(request.RoomId, request.DocumentId, ct);
                db.DealRoomDocuments.Remove(held);
                desk.Record(request.RoomId, DealRoomEventKind.DocumentRemoved, me, documentId: request.DocumentId);
                audit.Add(AuditActions.DealRoomDocumentRemoved, nameof(DealRoom), request.RoomId.ToString(), $"«{name}»: {number ?? "—"}");
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}
