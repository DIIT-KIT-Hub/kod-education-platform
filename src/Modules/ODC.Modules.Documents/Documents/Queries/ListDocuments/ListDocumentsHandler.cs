using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Search.Dtos;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
/// <param name="db">The organization's database (the annexes of the rows).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="register">The filters and the sorting of the register.</param>
/// <param name="visibility">What waits for the user, their own or as a substitute.</param>
/// <param name="textSearch">Reads where the searched words stand in the texts.</param>
internal sealed class ListDocumentsHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentRegister register, DocumentVisibility visibility, DocumentTextSearch textSearch) : IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>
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
        var all = db.Documents;
        var awaited = visibility.AwaitedStepsOf(me);

        // The counts of the participants, and the tags after them, are read for the page's rows only.
        // The members of a group another one acted for are asked for nothing any more, so they are not counted.
        // The main document stands for its annexes: a step only an annex still waits for is offered on its row.
        var page = await found.Value.Documents.ToPagedResultAsync(
            rows => rows.Select(d => new DocumentListItemDto(
                d.Id,
                d.RegistrationNumber,
                withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title,
                new DocumentTypeRefDto(
                    withheld.Contains(d.Id) ? d.SentVersion!.DocumentTypeId : d.DocumentTypeId,
                    DocumentTypeNames.Display(
                        withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.Name : d.DocumentType!.Name,
                        withheld.Contains(d.Id) ? d.SentVersion!.DocumentType!.IsBuiltIn : d.DocumentType!.IsBuiltIn)),
                d.Status,
                d.Author!.LastName + " " + d.Author.FirstName,
                withheld.Contains(d.Id) ? d.SentVersion!.OrganizationUnit!.Name : d.OrganizationUnit!.Name,
                d.CreatedAt,
                withheld.Contains(d.Id)
                    ? d.SentVersion!.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged)
                        + d.SentVersion.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed)
                    : d.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed) + d.Signers.Count(s => (s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged)
                        && !all.Any(a => a.PackageId == d.Id && a.Signers.Any(o => o.UserId == s.UserId && o.Status == SignerStatus.Pending))),
                withheld.Contains(d.Id)
                    ? d.SentVersion!.Signers.Count(static s => s.Role != ParticipantRole.Inform && s.Status != SignerStatus.Superseded) + d.SentVersion.InvitedSigners.Count
                    : d.Signers.Count(static s => s.Role != ParticipantRole.Inform && s.Status != SignerStatus.Superseded) + d.InvitedSigners.Count,
                awaited
                    .Where(s => d.PackageId == null && (s.DocumentId == d.Id || all.Any(a => a.Id == s.DocumentId && a.PackageId == d.Id)))
                    .OrderBy(s => s.UserId == me ? 0 : 1)
                    .ThenBy(static s => s.Order)
                    .Select(static s => (ParticipantRole?)s.Role)
                    .FirstOrDefault(),
                false,
                d.SubmittedAt,
                d.Author.PhotoId,
                d.ArchivedFrom,
                d.Signers.Where(static s => s.Status == SignerStatus.Pending).Select(static s => s.DueAt)
                    .Concat(d.InvitedSigners.Where(static i => i.Status == SignerStatus.Pending).Select(static i => i.DueAt))
                    .Min()
                    ?? all.Where(a => a.PackageId == d.Id).SelectMany(static a => a.Signers).Where(static s => s.Status == SignerStatus.Pending).Min(static s => s.DueAt),
                Array.Empty<string>(),
                withheld.Contains(d.Id) ? all.Count(a => a.PackageId == d.Id && a.SubmittedAt != null) : d.AnnexCount,
                d.PackageId,
                d.Origin)),
            request,
            cancellationToken);
        List<Guid> ids = [.. page.Items.Select(static d => d.Id)];
        var tags = await register.GetTagsAsync(ids, withheld, cancellationToken);
        var snippets = found.Value is { Matches: { } matches, Terms: { } terms } && ids.Count > 0
            ? await textSearch.ReadSnippetsAsync(matches, terms, ids, cancellationToken)
            : new Dictionary<Guid, DocumentSnippetDto>();

        // Read for the page's rows, like the tags: at most one round of a document, the earliest due first.
        var rounds = await visibility.AwaitedRoundsOf(me)
            .Where(r => ids.Contains(r.DocumentId))
            .Join(all, static r => r.DocumentId, static d => d.Id, static (r, d) => new { r.DocumentId, r.Id, r.DueAt, r.RequiresSignature, d.File.Sha256 })
            .ToListAsync(cancellationToken);
        var acquaintance = rounds
            .GroupBy(static r => r.DocumentId)
            .Select(static g => g.OrderBy(static r => r.DueAt ?? DateTimeOffset.MaxValue).ThenBy(static r => r.Id).First())
            .ToDictionary(static r => r.DocumentId, static r => new AwaitedAcquaintanceDto(r.Id, r.DueAt, r.RequiresSignature, r.Sha256));

        // The permissions are those of the request, known without a query: the rows are completed in memory.
        var items = page.Items.Select(d => d with
        {
            CanAct = MayAct(d.AwaitedRole),
            Tags = [.. tags[d.Id]],
            Snippet = snippets.GetValueOrDefault(d.Id),
            Acquaintance = acquaintance.GetValueOrDefault(d.Id),
        });
        return page with { Items = [.. items] };
    }

    /// <summary>
    /// Whether the current user holds the permission that what is asked of them needs (the same as the card's actions).
    /// </summary>
    /// <param name="awaited">What a document waits for from them, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they may do it.</returns>
    private bool MayAct(ParticipantRole? awaited) => awaited switch
    {
        ParticipantRole.Sign => currentUser.Has(Permissions.Documents.Sign),
        ParticipantRole.Seal => currentUser.Has(Permissions.Documents.Seal),
        ParticipantRole.Approve or ParticipantRole.Acknowledge => currentUser.Has(Permissions.Documents.View),
        _ => false,
    };
}
