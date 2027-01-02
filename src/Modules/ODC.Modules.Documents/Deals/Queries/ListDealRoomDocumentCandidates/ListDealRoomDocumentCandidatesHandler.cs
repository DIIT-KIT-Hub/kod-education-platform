using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;

/// <summary>
/// Searches among the documents the lead sees and manages.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="papers">The rules of their documents.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListDealRoomDocumentCandidatesHandler(OrganizationDbContext db, DealRoomDesk desk, DealRoomPapers papers, DocumentVisibility visibility)
    : IRequestHandler<ListDealRoomDocumentCandidatesQuery, Result<IReadOnlyList<DealRoomDocumentCandidateDto>>>
{
    /// <summary>
    /// The largest number of documents offered at once.
    /// </summary>
    private const int MaxCandidates = 20;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DealRoomDocumentCandidateDto>>> HandleAsync(ListDealRoomDocumentCandidatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindToLeadAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var held = db.Set<DealRoomDocument>().Where(d => d.RoomId == request.RoomId);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var seen = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().IgnoreAutoIncludes(), cancellationToken);
        var documents = (await papers.FilterOfferableAsync(seen, cancellationToken)).Where(d => !held.Any(h => h.DocumentId == d.Id));
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // The title of a document that is being corrected is not searched for whoever is shown its sent version.
            var pattern = SearchPattern.Containing(request.Search.Trim());
            documents = documents.Where(d => (EF.Functions.ILike(d.Title, pattern, SearchPattern.Escape) && !withheld.Contains(d.Id))
                || EF.Functions.ILike(d.RegistrationNumber!, pattern, SearchPattern.Escape));
        }

        var items = await documents
            .OrderByDescending(static d => d.CreatedAt)
            .ThenBy(static d => d.Id)
            .Take(MaxCandidates)
            .Select(d => new DealRoomDocumentCandidateDto(d.Id, d.RegistrationNumber, withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, d.Status, d.CreatedAt))
            .ToListAsync(cancellationToken);
        return Result<IReadOnlyList<DealRoomDocumentCandidateDto>>.Success(items);
    }
}
