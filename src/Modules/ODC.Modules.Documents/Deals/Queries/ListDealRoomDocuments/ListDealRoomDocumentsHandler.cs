using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;

/// <summary>
/// Reads the documents through <see cref="DocumentVisibility"/>, as every list of documents.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListDealRoomDocumentsHandler(OrganizationDbContext db, DealRoomDesk desk, DealRoomPapers papers, DocumentVisibility visibility)
    : IRequestHandler<ListDealRoomDocumentsQuery, Result<DealRoomDocumentsDto>>
{
    /// <inheritdoc />
    public async Task<Result<DealRoomDocumentsDto>> HandleAsync(ListDealRoomDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (mayLead, me) = (found.Value.MayLead, found.Value.UserId);
        var held = await db.DealRoomDocuments.AsNoTracking().Where(d => d.RoomId == request.RoomId).ToListAsync(cancellationToken);
        var ids = held.ConvertAll(static d => d.DocumentId);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var managed = await (await papers.FilterManagedAsync(db.Documents.AsNoTracking().Where(d => ids.Contains(d.Id)), cancellationToken))
            .Select(static d => d.Id)
            .ToListAsync(cancellationToken);
        var awaited = visibility.AwaitedStepsOf(me);
        var all = db.Documents;
        var seen = await (await visibility.FindAmongAsync(ids, cancellationToken))
            .Select(d => new
            {
                d.Id,
                d.RegistrationNumber,
                Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                TypeId = withheld.Contains(d.Id) ? d.SentVersion!.DocumentTypeId : d.DocumentTypeId,
                TypeName = withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.Name : d.DocumentType!.Name,
                IsBuiltIn = withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.IsBuiltIn : d.DocumentType!.IsBuiltIn,
                d.Status,
                AnnexCount = withheld.Contains(d.Id) ? all.Count(a => a.PackageId == d.Id && a.SubmittedAt != null) : d.AnnexCount,
                d.SubmittedAt,
                Awaited = awaited
                    .Where(s => s.DocumentId == d.Id || all.Any(a => a.Id == s.DocumentId && a.PackageId == d.Id))
                    .OrderBy(s => s.UserId == me ? 0 : 1)
                    .ThenBy(static s => s.Order)
                    .Select(static s => (ParticipantRole?)s.Role)
                    .FirstOrDefault(),
            })
            .ToDictionaryAsync(static d => d.Id, cancellationToken);
        var adders = held.Select(static d => d.AddedById).Distinct().ToList();
        var people = await db.Members.AsNoTracking()
            .Where(m => adders.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);
        List<DealRoomDocumentDto> items = [];
        foreach (var row in held.Where(d => seen.ContainsKey(d.DocumentId)).OrderBy(static d => d.Position).ThenBy(static d => d.AddedAt))
        {
            var document = seen[row.DocumentId];
            var manages = managed.Contains(row.DocumentId);
            items.Add(new DealRoomDocumentDto(
                document.Id,
                document.RegistrationNumber,
                document.Title,
                new DocumentTypeRefDto(document.TypeId, DocumentTypeNames.Display(document.TypeName, document.IsBuiltIn)),
                document.Status,
                document.AnnexCount,
                document.SubmittedAt,
                document.Awaited,
                people[row.AddedById],
                row.AddedAt,
                row.Position,
                row.ShowsDraft,
                CanShowDraft: mayLead && manages,
                CanRemove: mayLead || manages));
        }

        return new DealRoomDocumentsDto(items, mayLead ? held.Count - items.Count : 0);
    }
}
