using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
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
/// <param name="acting">Whose step of the route the user may decide.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetDocumentHandler(OrganizationDbContext db, PositionDirectory directory, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility, RouteActing acting, DomainEvents domainEvents) : IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>>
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
                .Include(static d => d.Signers).ThenInclude(static s => s.ActedBy)
                .Include(static d => d.Signatures).ThenInclude(static s => s.User)
                .Include(static d => d.Signatures).ThenInclude(static s => s.ActedForUser)
                .Include(static d => d.AnnulledSignatures).ThenInclude(static s => s.User)
                .Include(static d => d.AnnulledSignatures).ThenInclude(static s => s.ActedForUser)
                .Include(static d => d.Refusals).ThenInclude(static r => r.User)
                .Include(static d => d.Refusals).ThenInclude(static r => r.ActedForUser)
                .Include(static d => d.DocumentType)
                .Include(static d => d.Tags)
                .Include(static d => d.SentVersion!.OrganizationUnit)
                .Include(static d => d.SentVersion!.DocumentType)
                .Include(static d => d.SentVersion!.Tags)
                .Include(static d => d.SentVersion!.Signers).ThenInclude(static s => s.User)
                .Include(static d => d.SentVersion!.Signers).ThenInclude(static s => s.ActedBy),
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

        var isAuthor = document.AuthorId == me && currentUser.Has(Permissions.Documents.Create);
        var canManage = await desk.MayManageAsync(document, cancellationToken);
        var signing = currentUser.Has(Permissions.Documents.Sign) ? await acting.FindAsync(document, me, ParticipantRole.Sign, cancellationToken) : null;
        var approving = await acting.FindAsync(document, me, ParticipantRole.Approve, cancellationToken);
        var reading = await acting.FindAsync(document, me, ParticipantRole.Acknowledge, cancellationToken);
        var mayOpen = currentUser.Has(Permissions.Documents.View);
        var hasSignatures = document.Signatures.Count > 0;
        var actions = new DocumentActionsDto(
            CanEdit: isAuthor && document.IsEditable,
            CanSubmit: isAuthor && document.IsEditable && document.AsksSomebody,
            CanWithdraw: isAuthor && document.Status == DocumentStatus.InSigning && !hasSignatures,
            CanSign: signing is not null,
            CanReject: signing is not null,
            CanApprove: mayOpen && approving is not null,
            CanAcknowledge: mayOpen && reading is not null,
            CanArchive: canManage && document.CanBeArchived,
            CanRestore: canManage && document.Status == DocumentStatus.Archived,
            CanDelete: canManage && document.CanBeDeleted,
            CanMoveDeadline: canManage && document.CurrentStage is not null);

        var file = sent?.File ?? document.File;
        var stages = sent is null ? DescribeRoute(document, positions) : DescribeRoute(sent, positions);

        // A refusal the correction moved off the route still stands on the route as it was sent: it is not shown twice.
        var refusals = document.Refusals.Where(r => sent is null || !sent.Signers.Any(s => s.UserId == r.StepUserId && s.Status == SignerStatus.Rejected && s.DecidedAt == r.RefusedAt));

        var type = sent?.DocumentType ?? document.DocumentType!;
        var tags = sent is null ? document.Tags.Select(static t => t.Tag) : sent.Tags.Select(static t => t.Tag);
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
            new DocumentFileInfoDto(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf),
            document.CreatedAt,
            document.SubmittedAt,
            document.CompletedAt,
            stages,
            document.Signatures
                .OrderBy(static s => s.SignedAt)
                .Select(s => new DocumentSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Packaging, s.Level, s.KeyMedia, SignerCertificateDto.From(s.Certificate), s.SignedAt, SignedFileName.For(file.FileName, s.Format), s.File.Size, s.Check, s.ActedForUser?.FullName))
                .ToList(),
            actions,
            document.FirstSignature is { } first && SignatureChain.IsCumulative(first.Format) ? document.LatestSignature?.Id : null,
            document.AnnulledSignatures
                .OrderByDescending(static s => s.AnnulledAt)
                .ThenBy(static s => s.SignedAt)
                .Select(static s => new AnnulledSignatureItemDto(s.Id, s.UserId, s.User!.FullName, s.Format, s.Level, SignerCertificateDto.From(s.Certificate), s.SignedAt, s.Check, s.SignedFile.FileName, s.Reason, s.AnnulledAt, s.ActedForUser?.FullName))
                .ToList(),
            refusals
                .OrderByDescending(static r => r.RefusedAt)
                .Select(static r => new DocumentRefusalItemDto(r.Id, r.UserId, r.User!.FullName, r.Reason, r.RefusedAt, r.ActedForUser?.FullName))
                .ToList(),
            document.ArchivedFrom,
            DocumentFieldValueDto.Of(sent?.Fields ?? document.Fields),
            [.. tags.Order(StringComparer.CurrentCultureIgnoreCase)],
            DescribeActing(document, signing ?? approving ?? reading));
    }

    /// <summary>
    /// Names the absent participant in whose place the user acts.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="step">The step the user may decide.</param>
    /// <returns>The participant, or <see langword="null"/> when the step is the user's own or there is none.</returns>
    private static ActingForDto? DescribeActing(Document document, ActingStep? step)
        => step?.ActedFor is { } absent && document.Signers.FirstOrDefault(s => s.UserId == absent) is { User: { } person } place
            ? new ActingForDto(new UserRefDto(person.Id, person.FullName, person.PhotoId), place.Role)
            : null;

    /// <summary>
    /// The route as it is.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <returns>The stages.</returns>
    private static List<DocumentStageDto> DescribeRoute(Document document, Dictionary<Guid, string> positions)
    {
        var current = document.CurrentStage;
        var names = document.Addresses.ToDictionary(static a => a.Id, static a => a.Name);
        var participants = document.Signers.OrderBy(static s => s.Order).ToLookup(static s => s.Stage);
        var addressees = document.Addresses.OrderBy(static a => a.Order).ToLookup(static a => a.Stage);
        var stages = new List<DocumentStageDto>();
        foreach (var number in participants.Select(static g => g.Key).Union(addressees.Select(static g => g.Key)).Order())
        {
            var isCurrent = number == current;
            stages.Add(new DocumentStageDto(
                number,
                isCurrent,
                [.. participants[number].Select(s => DescribePlace(s, positions, names))],
                participants[number].FirstOrDefault()?.DaysLimit ?? addressees[number].FirstOrDefault()?.DaysLimit,
                isCurrent ? document.CurrentDueAt : null,
                [.. addressees[number].Select(static a => new StageAddresseeDto(a.Id, a.Kind, a.Name, a.Role, a.UnfilledSince is not null))]));
        }

        return stages;
    }

    /// <summary>
    /// The route as it was sent before the correction.
    /// </summary>
    /// <param name="sent">The sent version.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <returns>The stages.</returns>
    private static List<DocumentStageDto> DescribeRoute(SentVersion sent, Dictionary<Guid, string> positions)
    {
        var stages = new List<DocumentStageDto>();
        foreach (var stage in sent.Signers.OrderBy(static s => s.Order).GroupBy(static s => s.Stage).OrderBy(static g => g.Key))
        {
            stages.Add(new DocumentStageDto(stage.Key, false, [.. stage.Select(s => DescribePlace(s, positions))], stage.First().DaysLimit, null, []));
        }

        return stages;
    }

    /// <summary>
    /// A place of the route.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <param name="names">The names of the positions and groups the route is addressed to.</param>
    /// <returns>The participant.</returns>
    private static DocumentParticipantDto DescribePlace(DocumentSigner place, Dictionary<Guid, string> positions, Dictionary<Guid, string> names)
        => new(
            place.UserId,
            place.User!.FullName,
            positions.GetValueOrDefault(place.UserId),
            place.Role,
            place.Status,
            place.DecidedAt,
            place.Comment,
            place.User.PhotoId,
            place.Status == SignerStatus.Pending ? place.WaitingSince : null,
            place.ActedBy?.FullName,
            place.AddressId,
            place.AddressId is { } address ? names.GetValueOrDefault(address) : null);

    /// <summary>
    /// A place of the route that was sent.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <returns>The participant.</returns>
    private static DocumentParticipantDto DescribePlace(SentVersionSigner place, Dictionary<Guid, string> positions)
        => new(
            place.UserId,
            place.User!.FullName,
            positions.GetValueOrDefault(place.UserId),
            place.Role,
            place.Status,
            place.DecidedAt,
            place.Comment,
            place.User.PhotoId,
            null,
            place.ActedBy?.FullName,
            null,
            place.AddressName);
}
