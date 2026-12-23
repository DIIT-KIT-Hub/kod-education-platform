using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// Reads the document when visible.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetDocumentHandler(OrganizationDbContext db, PositionDirectory directory, ICurrentUser currentUser, DocumentService desk, DomainEvents domainEvents) : IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentDetailsDto>> HandleAsync(GetDocumentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var document = await db.FirstOrDefaultSplitAsync(
            db.Documents
                .AsNoTracking()
                .Include(static d => d.Author)
                .Include(static d => d.OrganizationUnit)
                .Include(static d => d.Signers).ThenInclude(static s => s.User)
                .Include(static d => d.Signatures).ThenInclude(static s => s.User)
                .Include(static d => d.AnnulledSignatures).ThenInclude(static s => s.User)
                .Include(static d => d.Refusals).ThenInclude(static r => r.User),
            d => d.Id == id,
            cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        var signerIds = document.Signers.Select(static s => s.UserId).ToList();
        var positions = (await directory.GetPrimaryAsync(signerIds, cancellationToken)).ToDictionary(static p => p.Key, static p => p.Value.InUnit);

        // Opening the document answers the notifications about it.
        domainEvents.Raise(new ItemSeen(me, id));

        var isAuthor = document.AuthorId == me && currentUser.Has(Permissions.Documents.Create);
        var canManage = await desk.MayManageAsync(document, cancellationToken);
        var awaitingMe = document.IsAwaitingSignatureFrom(me) && currentUser.Has(Permissions.Documents.Sign);
        var hasSignatures = document.Signatures.Count > 0;
        var actions = new DocumentActionsDto(
            CanEdit: isAuthor && document.IsEditable,
            CanSubmit: isAuthor && document.IsEditable && document.Signers.Count > 0,
            CanWithdraw: isAuthor && document.Status == DocumentStatus.InSigning && !hasSignatures,
            CanSign: awaitingMe,
            CanReject: awaitingMe,
            CanArchive: canManage && document.CanBeArchived,
            CanRestore: canManage && document.Status == DocumentStatus.Archived,
            CanDelete: canManage && document.CanBeDeleted);

        return new DocumentDetailsDto(
            document.Id,
            document.RegistrationNumber,
            document.Title,
            document.Description,
            document.Kind,
            document.Status,
            document.SigningMode,
            SignatureProfileDto.Of(document),
            new UserRefDto(document.AuthorId, document.Author!.FullName, document.Author.PhotoId),
            new UnitRefDto(document.OrganizationUnitId, document.OrganizationUnit!.Name),
            new DocumentFileInfoDto(document.File.FileName, document.File.ContentType, document.File.Size, document.File.Sha256, document.File.IsPdf),
            document.CreatedAt,
            document.SubmittedAt,
            document.CompletedAt,
            document.Signers
                .OrderBy(static s => s.Order)
                .Select(s => new DocumentSignerItemDto(s.UserId, s.User!.FullName, positions.GetValueOrDefault(s.UserId), s.Order, s.Status, s.DecidedAt, s.Comment, s.User.PhotoId))
                .ToList(),
            document.Signatures
                .OrderBy(static s => s.SignedAt)
                .Select(s => new DocumentSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Packaging, s.Level, s.KeyMedia, SignerCertificateDto.From(s.Certificate), s.SignedAt, SignedFileName.For(document.File.FileName, s.Format), s.File.Size, s.Check))
                .ToList(),
            actions,
            document.FirstSignature is { } first && SignatureChain.IsCumulative(first.Format) ? document.LatestSignature?.Id : null,
            document.AnnulledSignatures
                .OrderByDescending(static s => s.AnnulledAt)
                .ThenBy(static s => s.SignedAt)
                .Select(static s => new AnnulledSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Level, SignerCertificateDto.From(s.Certificate), s.SignedAt, s.Check, s.SignedFile.FileName, s.Reason, s.AnnulledAt))
                .ToList(),
            document.Refusals
                .OrderByDescending(static r => r.RefusedAt)
                .Select(static r => new DocumentRefusalItemDto(r.Id, r.UserId, r.User!.FullName, r.Reason, r.RefusedAt))
                .ToList(),
            document.ArchivedFrom);
    }
}
