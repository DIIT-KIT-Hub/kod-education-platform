using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Seals.Services;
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
/// <param name="access">Since when the former versions and refusals are the user's to read.</param>
/// <param name="steps">Which step the user may take with a key: a signature or the seal.</param>
/// <param name="acting">Whose step of the route the user may decide without one.</param>
/// <param name="textSearch">Tells whether the text of the file can be searched.</param>
/// <param name="externalInvitations">Tells where the invitations of people without an account stand.</param>
/// <param name="annulment">Tells of the annulment of the document, or of the document an act annuls.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetDocumentHandler(
    OrganizationDbContext db,
    PositionDirectory directory,
    ICurrentUser currentUser,
    DocumentService desk,
    DocumentVisibility visibility,
    DocumentAccess access,
    SigningSteps steps,
    RouteActing acting,
    DocumentTextSearch textSearch,
    ExternalInvitations externalInvitations,
    AnnulmentCard annulment,
    DomainEvents domainEvents) : IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>>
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
                .Include(static d => d.Counterparties).ThenInclude(static c => c.Counterparty)
                .Include(static d => d.SentVersion!.OrganizationUnit)
                .Include(static d => d.SentVersion!.DocumentType)
                .Include(static d => d.SentVersion!.Tags)
                .Include(static d => d.SentVersion!.Counterparties).ThenInclude(static c => c.Counterparty)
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
        if (!request.IsQuiet)
        {
            domainEvents.Raise(new ItemSeen(me, id));
        }

        var package = document.AnnexCount == 0
            ? null
            : await DocumentPackages.ReadAsync(
                db,
                db.Documents.AsNoTracking().Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures),
                id,
                cancellationToken);
        var (actions, step) = await GetActionsAsync(document, package, me, cancellationToken);

        var file = sent?.File ?? document.File;

        var invitations = await externalInvitations.DescribeAsync(document, cancellationToken);
        var isAuthor = document.AuthorId == me && !visibility.IsGuest;

        // Why a stage is or is not on the route is the organization's own business.
        IReadOnlyList<ConditionalStage> conditional = visibility.IsGuest ? [] : sent?.ConditionalStages ?? document.ConditionalStages;
        var conditions = StageConditions.OnRoute(conditional);

        // A document everybody of the stage signed may still wait for them on its annexes: the stage is the package's.
        var stages = sent is null
            ? DescribeRoute(document, positions, package?.CurrentStage ?? document.CurrentStage, package?.CurrentDueAt ?? document.CurrentDueAt, conditions, i => ExternalParticipantDto.Of(i, invitations.GetValueOrDefault(i.Id), isAuthor))
            : DescribeRoute(sent, positions, conditions);

        // A refusal the correction moved off the route still stands on the route as it was sent: it is not shown twice.
        var formerSince = await access.FindFormerSinceAsync(document, cancellationToken);
        var refusals = document.Refusals.Where(r => formerSince is null || r.RefusedAt >= formerSince).Where(r => sent is null
            || (!sent.Signers.Any(s => s.UserId == r.StepUserId && s.Status == SignerStatus.Rejected && s.DecidedAt == r.RefusedAt)
                && !sent.InvitedSigners.Any(i => i.InvitedSignerId == r.InvitedSignerId && i.Status == SignerStatus.Rejected && i.DecidedAt == r.RefusedAt)));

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
                .Select(s => new DocumentSignatureItemDto(s.Id, s.SignerId, s.SignerName, s.Format, s.Packaging, s.Level, s.KeyMedia, SignerCertificateDto.From(s.Certificate), s.SignedAt, SignedFileName.For(file.FileName, s.Format), s.File.Size, s.Check, s.ActedForUser?.FullName, s.InvitedSignerId is not null, s.Kind, s.OrganizationCode, s.OrganizationName))
                .ToList(),
            actions,
            document.FirstSignature is { } first && SignatureChain.IsCumulative(first.Format) ? document.LatestSignature?.Id : null,
            document.AnnulledSignatures
                .Where(s => formerSince is null || s.AnnulledAt >= formerSince)
                .OrderByDescending(static s => s.AnnulledAt)
                .ThenBy(static s => s.SignedAt)
                .Select(static s => new AnnulledSignatureItemDto(s.Id, s.SignerId, s.SignerName, s.Format, s.Level, SignerCertificateDto.From(s.Certificate), s.SignedAt, s.Check, s.SignedFile.FileName, s.Reason, s.AnnulledAt, s.ActedForUser?.FullName, s.InvitedSignerId is not null, s.Kind, s.OrganizationCode, s.OrganizationName))
                .ToList(),
            refusals
                .OrderByDescending(static r => r.RefusedAt)
                .Select(static r => new DocumentRefusalItemDto(r.Id, r.RefuserId, r.RefuserName, r.Reason, r.RefusedAt, r.ActedForUser?.FullName))
                .ToList(),
            document.ArchivedFrom,
            DocumentFieldValueDto.Of(sent?.Fields ?? document.Fields),
            [.. tags.Order(StringComparer.CurrentCultureIgnoreCase)],
            counterparties,
            await CountAnnexesAsync(document, sent, cancellationToken),
            await FindMainAsync(document, cancellationToken),
            DescribeActing(document, step),
            document.Origin,
            document.RegisteredOn,
            sent is null && !visibility.IsGuest && ContractDesk.HasCard(document),
            await annulment.DescribeAsync(document, cancellationToken),
            await annulment.FindOriginalAsync(document, cancellationToken),
            await DescribeSkippedAsync(conditional, cancellationToken),
            actions.CanEdit ? document.Revision : null,
            actions.CanAnnul ? AnnulmentCard.DescribeParties(document, positions) : [],
            actions.CanEdit ? AnnexRevisionDto.Of(package) : []);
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
    /// <param name="current">The stage the document is on with its annexes, if it is on its route.</param>
    /// <param name="dueAt">The deadline of that stage.</param>
    /// <param name="conditions">The conditions of the stages by their numbers.</param>
    /// <param name="describe">Describes a person without an account.</param>
    /// <returns>The stages.</returns>
    private static List<DocumentStageDto> DescribeRoute(
        Document document,
        Dictionary<Guid, string> positions,
        int? current,
        DateTimeOffset? dueAt,
        IReadOnlyDictionary<int, IReadOnlyList<StageCondition>> conditions,
        Func<InvitedSigner, ExternalParticipantDto> describe)
    {
        var names = document.Addresses.ToDictionary(static a => a.Id, static a => a.Name);
        var participants = document.Signers.Select(s => (s.Stage, s.Order, s.DaysLimit, Place: DescribePlace(s, positions, names)))
            .Concat(document.InvitedSigners.Select(i => (i.Stage, i.Order, i.DaysLimit, Place: DescribePlace(i, describe(i)))))
            .OrderBy(static p => p.Order)
            .ToLookup(static p => p.Stage);
        var addressees = document.Addresses.OrderBy(static a => a.Order).ToLookup(static a => a.Stage);
        var stages = new List<DocumentStageDto>();
        foreach (var number in participants.Select(static g => g.Key).Union(addressees.Select(static g => g.Key)).Order())
        {
            var isCurrent = number == current;
            stages.Add(new DocumentStageDto(
                number,
                isCurrent,
                [.. participants[number].Select(static p => p.Place)],
                participants[number].Select(static p => p.DaysLimit).FirstOrDefault() ?? addressees[number].FirstOrDefault()?.DaysLimit,
                isCurrent ? dueAt : null,
                [.. addressees[number].Select(static a => new StageAddresseeDto(a.Id, a.Kind, a.Name, a.Role, a.UnfilledSince is not null))],
                StageConditionDto.Of(conditions.GetValueOrDefault(number))));
        }

        return stages;
    }

    /// <summary>
    /// The route as it was sent before the correction.
    /// </summary>
    /// <param name="sent">The sent version.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <param name="conditions">The conditions of the stages by their numbers.</param>
    /// <returns>The stages.</returns>
    private static List<DocumentStageDto> DescribeRoute(SentVersion sent, Dictionary<Guid, string> positions, IReadOnlyDictionary<int, IReadOnlyList<StageCondition>> conditions)
    {
        var stages = new List<DocumentStageDto>();
        var places = sent.Signers.Select(s => (s.Stage, s.Order, s.DaysLimit, Place: DescribePlace(s, positions)))
            .Concat(sent.InvitedSigners.Select(static i => (i.Stage, i.Order, i.DaysLimit, Place: DescribePlace(i))))
            .OrderBy(static p => p.Order);
        foreach (var stage in places.GroupBy(static p => p.Stage).OrderBy(static g => g.Key))
        {
            stages.Add(new DocumentStageDto(stage.Key, false, [.. stage.Select(static p => p.Place)], stage.First().DaysLimit, null, [], StageConditionDto.Of(conditions.GetValueOrDefault(stage.Key))));
        }

        return stages;
    }

    /// <summary>
    /// The place of a person without an account.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="description">What is told of them beside the name.</param>
    /// <returns>The participant.</returns>
    private static DocumentParticipantDto DescribePlace(InvitedSigner place, ExternalParticipantDto description)
        => new(
            place.Id,
            place.Name,
            null,
            ParticipantRole.Sign,
            place.Status,
            place.DecidedAt,
            place.Comment,
            null,
            place.Status == SignerStatus.Pending ? place.WaitingSince : null,
            null,
            null,
            null,
            description);

    /// <summary>
    /// The place of a person without an account on the route that was sent.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <returns>The participant.</returns>
    private static DocumentParticipantDto DescribePlace(SentVersionInvited place)
        => new(
            place.InvitedSignerId,
            place.Name,
            null,
            ParticipantRole.Sign,
            place.Status,
            place.DecidedAt,
            place.Comment,
            null,
            null,
            null,
            null,
            null,
            new ExternalParticipantDto(null, null, null, null, false, null));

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
            place.AddressId is { } address ? names.GetValueOrDefault(address) : null,
            null);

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
            place.AddressName,
            null);

    /// <summary>
    /// Describes the stages left out of the route.
    /// </summary>
    /// <param name="conditional">The conditional stages the user is told of.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The skipped ones in order.</returns>
    private async Task<List<SkippedStageDto>> DescribeSkippedAsync(IReadOnlyList<ConditionalStage> conditional, CancellationToken cancellationToken)
    {
        var skipped = conditional.Where(static s => s.Skipped is not null).Select(static s => (s.Stage, Skipped: s.Skipped!)).ToList();
        if (skipped.Count == 0)
        {
            return [];
        }

        var ids = skipped.SelectMany(static s => s.Skipped.Places).Where(static p => p.Address is null).Select(static p => p.UserId).Distinct().ToList();
        var people = await db.Members.AsNoTracking().Where(m => ids.Contains(m.Id)).ToListAsync(cancellationToken);
        var names = people.ToDictionary(static m => m.Id, static m => m.FullName);
        return skipped.ConvertAll(s =>
        {
            var places = s.Skipped.Places.Select(p => new SkippedPlaceDto(p.Address?.Name ?? names.GetValueOrDefault(p.UserId), p.Role));
            var reasons = s.Skipped.Reasons.Select(static r => new SkipReasonDto(StageConditionDto.Of(r.Condition), r.Seen));
            return new SkippedStageDto(s.Stage, [.. places], [.. reasons]);
        });
    }

    /// <summary>
    /// What the user may do now with the document and its annexes, and whose step of the route they would decide.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="package">The document with its annexes, or <see langword="null"/> when it has none.</param>
    /// <param name="me">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The actions, and the step (of an absent participant when the user stands in for them).</returns>
    private async Task<(DocumentActionsDto Actions, ActingStep? Step)> GetActionsAsync(Document document, DocumentPackage? package, Guid me, CancellationToken cancellationToken)
    {
        var signing = await steps.FindAsync(document, me, cancellationToken);
        if (document.IsAnnex)
        {
            return (new DocumentActionsDto(false, false, false, signing is { IsSeal: false }, false, false, false, false, false, false, false, signing is { IsSeal: true }), signing?.Acting);
        }

        var whole = package ?? new DocumentPackage(document, []);
        var isAuthor = document.AuthorId == me && currentUser.Has(Permissions.Documents.Create);
        var canManage = await desk.MayManageAsync(document, cancellationToken);
        var mayOpen = currentUser.Has(Permissions.Documents.View);
        var refusing = signing ?? await steps.FindAsync(whole, me, cancellationToken);
        var approving = mayOpen ? await acting.FindAsync(whole, me, ParticipantRole.Approve, cancellationToken) : null;
        var reading = mayOpen ? await acting.FindAsync(whole, me, ParticipantRole.Acknowledge, cancellationToken) : null;
        var actions = new DocumentActionsDto(
            CanEdit: isAuthor && document.IsEditable,
            CanSubmit: isAuthor && document.IsEditable && document.AsksSomebody,
            CanWithdraw: isAuthor && document.Status == DocumentStatus.InSigning && (document.IsAnnulmentAct || !whole.HasSignatures),
            CanSign: signing is { IsSeal: false },
            CanReject: refusing is not null,
            CanApprove: approving is not null,
            CanAcknowledge: reading is not null,
            CanArchive: canManage && whole.CanBeArchived,
            CanRestore: canManage && document.Status == DocumentStatus.Archived && document.AnnulsDocumentId is null,
            CanDelete: canManage && whole.CanBeDeleted,
            CanMoveDeadline: canManage && whole.CurrentStage is not null,
            CanSeal: signing is { IsSeal: true },
            CanAnnul: canManage && !visibility.IsGuest && currentUser.Has(Permissions.Documents.Create) && document.MayBeAnnulled);
        return (actions, refusing?.Acting ?? approving ?? reading);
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

        var main = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.SentVersion).FirstAsync(d => d.Id == mainId, cancellationToken);
        var sent = await visibility.FindShownVersionAsync(main, cancellationToken);
        return new MainDocumentDto(main.Id, main.RegistrationNumber, sent?.Title ?? main.Title);
    }
}
