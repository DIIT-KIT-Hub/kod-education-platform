using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Search.Dtos;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Services;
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
/// Reads the document when visible: as it was sent to a participant while the author corrects it (review R2-C02).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="visibility">Which version of the document the user sees.</param>
/// <param name="textSearch">Tells whether the text of the file can be searched.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetDocumentHandler(OrganizationDbContext db, PositionDirectory directory, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility, DocumentTextSearch textSearch, DomainEvents domainEvents) : IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>>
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
                .Include(static d => d.Refusals).ThenInclude(static r => r.User)
                .Include(static d => d.DocumentType)
                .Include(static d => d.Tags)
                .Include(static d => d.Counterparties).ThenInclude(static c => c.Counterparty)
                .Include(static d => d.SentVersion!.OrganizationUnit)
                .Include(static d => d.SentVersion!.DocumentType)
                .Include(static d => d.SentVersion!.Tags)
                .Include(static d => d.SentVersion!.Counterparties).ThenInclude(static c => c.Counterparty)
                .Include(static d => d.SentVersion!.Signers).ThenInclude(static s => s.User),
            d => d.Id == id,
            cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        var sent = await visibility.FindShownVersionAsync(document, cancellationToken);
        var signerIds = (sent is null ? document.Signers.Select(static s => s.UserId) : sent.Signers.Select(static s => s.UserId)).ToList();
        var positions = (await directory.GetPrimaryAsync(signerIds, cancellationToken)).ToDictionary(static p => p.Key, static p => p.Value.InUnit);

        // Opening the document answers the notifications about it.
        domainEvents.Raise(new ItemSeen(me, id));

        var package = document.AnnexCount == 0
            ? null
            : await DocumentPackages.ReadAsync(
                db,
                db.Documents.AsNoTracking().Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures),
                id,
                cancellationToken);
        var actions = await GetActionsAsync(document, package, me, cancellationToken);

        var file = sent?.File ?? document.File;
        var route = sent is null
            ? document.Signers.OrderBy(static s => s.Order).Select(s => (s.Stage, s.DaysLimit, Participant: new DocumentParticipantDto(s.UserId, s.User!.FullName, positions.GetValueOrDefault(s.UserId), s.Role, s.Status, s.DecidedAt, s.Comment, s.User.PhotoId, s.Status == SignerStatus.Pending ? s.WaitingSince : null)))
            : sent.Signers.OrderBy(static s => s.Order).Select(s => (s.Stage, s.DaysLimit, Participant: new DocumentParticipantDto(s.UserId, s.User!.FullName, positions.GetValueOrDefault(s.UserId), s.Role, s.Status, s.DecidedAt, s.Comment, s.User.PhotoId, null)));

        // A document everybody of the stage signed may still wait for them on its annexes: the stage is the package's.
        var currentStage = sent is null ? package?.CurrentStage ?? document.CurrentStage : null;
        var dueAt = package?.CurrentDueAt ?? document.CurrentDueAt;
        var stages = route
            .GroupBy(static p => (p.Stage, p.DaysLimit), static p => p.Participant)
            .OrderBy(static g => g.Key.Stage)
            .Select(g => new DocumentStageDto(g.Key.Stage, g.Key.Stage == currentStage, [.. g], g.Key.DaysLimit, g.Key.Stage == currentStage ? dueAt : null))
            .ToList();

        // A refusal the correction moved off the route still stands on the route as it was sent: it is not shown twice.
        var refusals = document.Refusals.Where(r => sent is null || !sent.Signers.Any(s => s.UserId == r.UserId && s.Status == SignerStatus.Rejected && s.DecidedAt == r.RefusedAt));

        var type = sent?.DocumentType ?? document.DocumentType!;
        var tags = sent is null ? document.Tags.Select(static t => t.Tag) : sent.Tags.Select(static t => t.Tag);

        // Whom the organization deals with is nothing a person of another organization is told; nor do they search the texts.
        IReadOnlyList<CounterpartyRefDto> counterparties = [];
        (DocumentTextStatus? Status, bool IsTruncated) text = (null, false);
        if (!visibility.IsGuest)
        {
            text = await textSearch.GetStatusAsync(document.Id, file.Sha256, cancellationToken);
            counterparties = CounterpartyRefDto.Of(sent is null ? document.Counterparties.Select(static c => c.Counterparty!) : sent.Counterparties.Select(static c => c.Counterparty!));
        }

        return new DocumentDetailsDto(
            document.Id,
            document.RegistrationNumber,
            sent?.Title ?? document.Title,
            sent is null ? document.Description : sent.Description,
            new DocumentTypeRefDto(type.Id, DocumentTypeNames.Display(type.Name, type.IsBuiltIn)),
            document.Status,
            sent is null ? SignatureProfileDto.Of(document) : SignatureProfileDto.Of(sent),
            new UserRefDto(document.AuthorId, document.Author!.FullName, document.Author.PhotoId),
            sent is null
                ? new UnitRefDto(document.OrganizationUnitId, document.OrganizationUnit!.Name)
                : new UnitRefDto(sent.OrganizationUnitId, sent.OrganizationUnit!.Name),
            new DocumentFileInfoDto(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf, text.Status, text.IsTruncated),
            document.CreatedAt,
            document.SubmittedAt,
            document.CompletedAt,
            stages,
            document.Signatures
                .OrderBy(static s => s.SignedAt)
                .Select(s => new DocumentSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Packaging, s.Level, s.KeyMedia, SignerCertificateDto.From(s.Certificate), s.SignedAt, SignedFileName.For(file.FileName, s.Format), s.File.Size, s.Check))
                .ToList(),
            actions,
            document.FirstSignature is { } first && SignatureChain.IsCumulative(first.Format) ? document.LatestSignature?.Id : null,
            document.AnnulledSignatures
                .OrderByDescending(static s => s.AnnulledAt)
                .ThenBy(static s => s.SignedAt)
                .Select(static s => new AnnulledSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Level, SignerCertificateDto.From(s.Certificate), s.SignedAt, s.Check, s.SignedFile.FileName, s.Reason, s.AnnulledAt))
                .ToList(),
            refusals
                .OrderByDescending(static r => r.RefusedAt)
                .Select(static r => new DocumentRefusalItemDto(r.Id, r.UserId, r.User!.FullName, r.Reason, r.RefusedAt))
                .ToList(),
            document.ArchivedFrom,
            DocumentFieldValueDto.Of(sent?.Fields ?? document.Fields),
            [.. tags.Order(StringComparer.CurrentCultureIgnoreCase)],
            counterparties,
            await CountAnnexesAsync(document, sent, cancellationToken),
            await FindMainAsync(document, cancellationToken));
    }

    /// <summary>
    /// What the user may do now with the document and its annexes.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="package">The document with its annexes, or <see langword="null"/> when it has none.</param>
    /// <param name="me">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The actions.</returns>
    private async Task<DocumentActionsDto> GetActionsAsync(Document document, DocumentPackage? package, Guid me, CancellationToken cancellationToken)
    {
        var canSign = currentUser.Has(Permissions.Documents.Sign) && document.IsAwaitingSignatureFrom(me);
        if (document.IsAnnex)
        {
            return new DocumentActionsDto(false, false, false, canSign, false, false, false, false, false, false, false);
        }

        var whole = package ?? new DocumentPackage(document, []);
        var isAuthor = document.AuthorId == me && currentUser.Has(Permissions.Documents.Create);
        var canManage = await desk.MayManageAsync(document, cancellationToken);
        var mayOpen = currentUser.Has(Permissions.Documents.View);
        return new DocumentActionsDto(
            CanEdit: isAuthor && document.IsEditable,
            CanSubmit: isAuthor && document.IsEditable && document.Signers.Any(static s => RouteRules.IsBlocking(s.Role)),
            CanWithdraw: isAuthor && document.Status == DocumentStatus.InSigning && !whole.HasSignatures,
            CanSign: canSign,
            CanReject: currentUser.Has(Permissions.Documents.Sign) && whole.IsAwaiting(me, ParticipantRole.Sign),
            CanApprove: mayOpen && whole.IsAwaiting(me, ParticipantRole.Approve),
            CanAcknowledge: mayOpen && whole.IsAwaiting(me, ParticipantRole.Acknowledge),
            CanArchive: canManage && whole.CanBeArchived,
            CanRestore: canManage && document.Status == DocumentStatus.Archived,
            CanDelete: canManage && whole.CanBeDeleted,
            CanMoveDeadline: canManage && whole.CurrentStage is not null);
    }

    /// <summary>
    /// How many annexes the user is told of: while the author corrects the package, whoever sees it as it was sent is not
    /// told of those added since.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="sent">The version it is shown from, if it is not shown as it is.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their number.</returns>
    private async Task<int> CountAnnexesAsync(Document document, SentVersion? sent, CancellationToken cancellationToken)
        => sent is null || document.AnnexCount == 0
            ? document.AnnexCount
            : await db.Documents.CountAsync(d => d.PackageId == document.Id && d.SubmittedAt != null, cancellationToken);

    /// <summary>
    /// Finds the main document of an annex, as the user sees it.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The main document, or <see langword="null"/> when the document is no annex.</returns>
    private async Task<MainDocumentDto?> FindMainAsync(Document document, CancellationToken cancellationToken)
    {
        if (document.PackageId is not { } mainId || !await desk.IsVisibleAsync(mainId, cancellationToken))
        {
            return null;
        }

        var main = await db.Documents.AsNoTracking().Include(static d => d.SentVersion).FirstAsync(d => d.Id == mainId, cancellationToken);
        var sent = await visibility.FindShownVersionAsync(main, cancellationToken);
        return new MainDocumentDto(main.Id, main.RegistrationNumber, sent?.Title ?? main.Title);
    }
}
