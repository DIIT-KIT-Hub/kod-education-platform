using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.ListDocuments;

/// <summary>
/// Filters, sorts and pages the documents. One that is being corrected is found, sorted and shown to its signers by what
/// they were sent (review R2-C02).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ListDocumentsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentVisibility visibility,
    TimeProvider timeProvider) : IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<DocumentListItemDto>>> HandleAsync(ListDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        // Every section is a part of what the user sees: a former member who came back as a guest finds none of the
        // documents they authored or signed while they worked here (review R2-T01).
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        documents = request.Scope switch
        {
            DocumentScope.AwaitingMe => documents.Where(d =>
                d.Status == DocumentStatus.InSigning
                && d.Signers.Any(s => s.UserId == me && s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform
                    && !d.Signers.Any(o => o.Status == SignerStatus.Pending && o.Role != ParticipantRole.Inform && o.Stage < s.Stage))),
            DocumentScope.Authored => documents.Where(d => d.AuthorId == me),
            DocumentScope.Involved => documents.Where(d => d.Signers.Any(s => s.UserId == me)),
            DocumentScope.SignedByMe => documents.Where(d => d.Signers.Any(s => s.UserId == me && s.Status == SignerStatus.Signed)),
            DocumentScope.Archive => documents.Where(static d => d.Status == DocumentStatus.Archived),
            _ => documents,
        };

        // The archive is a section of its own: a working list leaves its documents out, unless they are asked for by
        // their state or counted among those signed this month (the home page counts every signature).
        if (request.Scope != DocumentScope.Archive && request.Status != DocumentStatus.Archived && request.SignedThisMonth != true)
        {
            documents = documents.Where(static d => d.Status != DocumentStatus.Archived);
        }

        if (request.Status is { } status)
        {
            documents = documents.Where(d => d.Status == status);
        }

        if (request.Kind is { } kind)
        {
            documents = documents.Where(d => (d.Kind == kind && !withheld.Contains(d.Id)) || (d.SentVersion!.Kind == kind && withheld.Contains(d.Id)));
        }

        if (request.SignedThisMonth == true)
        {
            var monthStart = KyivTime.StartOfMonth(timeProvider.GetUtcNow());
            documents = documents.Where(d => d.Signers.Any(s => s.UserId == me && s.Status == SignerStatus.Signed && s.DecidedAt >= monthStart));
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            documents = await visibility.SeesEverythingAsync(cancellationToken)
                ? documents.Where(d => EF.Functions.ILike(d.Title, pattern) || EF.Functions.ILike(d.RegistrationNumber, pattern))
                : documents.Where(d => EF.Functions.ILike(d.RegistrationNumber, pattern)
                    || (EF.Functions.ILike(d.Title, pattern) && !withheld.Contains(d.Id))
                    || (EF.Functions.ILike(d.SentVersion!.Title, pattern) && withheld.Contains(d.Id)));
        }

        documents = (request.SortBy switch
        {
            "number" => documents.OrderByDirection(static d => d.RegistrationNumber, request.IsDescending),
            "title" => documents.OrderByDirection(d => withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, request.IsDescending),
            "status" => documents.OrderByDirection(static d => d.Status, request.IsDescending),
            "created" => documents.OrderByDirection(static d => d.CreatedAt, request.IsDescending),
            _ => documents.OrderByDescending(static d => d.CreatedAt),
        }).ThenById();

        // The counts of the participants are read for the page's rows only.
        return await documents.ToPagedResultAsync(
            rows => rows.Select(d => new DocumentListItemDto(
                d.Id,
                d.RegistrationNumber,
                withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                withheld.Contains(d.Id) ? d.SentVersion!.Kind : d.Kind,
                d.Status,
                d.Author!.LastName + " " + d.Author.FirstName,
                withheld.Contains(d.Id) ? d.SentVersion!.OrganizationUnit!.Name : d.OrganizationUnit!.Name,
                d.CreatedAt,
                withheld.Contains(d.Id) ? d.SentVersion!.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged) : d.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged),
                withheld.Contains(d.Id) ? d.SentVersion!.Signers.Count(static s => s.Role != ParticipantRole.Inform) : d.Signers.Count(static s => s.Role != ParticipantRole.Inform),
                d.Signers
                    .Where(s => d.Status == DocumentStatus.InSigning && s.UserId == me && s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform
                        && !d.Signers.Any(o => o.Status == SignerStatus.Pending && o.Role != ParticipantRole.Inform && o.Stage < s.Stage))
                    .Select(static s => (ParticipantRole?)s.Role)
                    .FirstOrDefault(),
                d.Author.PhotoId,
                d.ArchivedFrom)),
            request,
            cancellationToken);
    }
}
