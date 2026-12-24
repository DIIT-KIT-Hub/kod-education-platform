using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.ListDocuments;

/// <summary>
/// Pages the documents <see cref="DocumentRegister"/> finds. One that is being corrected is shown to its signers by what
/// they were sent (review R2-C02).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="register">The filters and the sorting of the register.</param>
internal sealed class ListDocumentsHandler(ICurrentUser currentUser, DocumentRegister register) : IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<DocumentListItemDto>>> HandleAsync(ListDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await register.FindAsync(request, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var withheld = found.Value.Withheld;

        // The counts of the participants are read for the page's rows only.
        var page = await found.Value.Documents.ToPagedResultAsync(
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
                false,
                d.SubmittedAt,
                d.Author.PhotoId,
                d.ArchivedFrom,
                d.Signers.Where(static s => s.Status == SignerStatus.Pending).Min(static s => s.DueAt))),
            request,
            cancellationToken);

        // The permissions are those of the request, known without a query: the rows are completed in memory.
        return page with { Items = [.. page.Items.Select(item => item with { CanAct = MayAct(item.AwaitedRole) })] };
    }

    /// <summary>
    /// Whether the current user holds the permission that what is asked of them needs (the same as the card's actions).
    /// </summary>
    /// <param name="awaited">What a document waits for from them, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they may do it.</returns>
    private bool MayAct(ParticipantRole? awaited) => awaited switch
    {
        ParticipantRole.Sign => currentUser.Has(Permissions.Documents.Sign),
        ParticipantRole.Approve or ParticipantRole.Acknowledge => currentUser.Has(Permissions.Documents.View),
        _ => false,
    };
}
