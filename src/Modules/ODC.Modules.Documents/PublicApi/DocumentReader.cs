using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// Answers <see cref="IDocumentReader"/> with the module's own queries, each through its pipeline, and leaves out what is no
/// other module's: the texts people wrote, the taxpayer numbers and the codes of the printed copies.
/// </summary>
/// <param name="documents">Reads the register.</param>
/// <param name="document">Reads a document.</param>
/// <param name="links">Reads its links.</param>
/// <param name="history">Reads its history.</param>
/// <param name="verification">Reads the evidence of its signatures.</param>
/// <param name="types">Reads the types.</param>
/// <param name="routes">Reads the saved routes.</param>
/// <param name="currentUser">The person the documents are read as.</param>
internal sealed class DocumentReader(
    IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>> documents,
    IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> document,
    IRequestHandler<ListDocumentLinksQuery, Result<DocumentLinksDto>> links,
    IRequestHandler<GetDocumentHistoryQuery, Result<DocumentHistoryDto>> history,
    IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>> verification,
    IRequestHandler<ListDocumentTypesQuery, IReadOnlyList<DocumentTypeOptionDto>> types,
    IRequestHandler<ListSavedRoutesQuery, IReadOnlyList<SavedRouteDto>> routes,
    ICurrentUser currentUser) : IDocumentReader
{
    /// <inheritdoc />
    public IReadOnlyList<string> Scopes { get; } = Enum.GetNames<DocumentScope>();

    /// <inheritdoc />
    public IReadOnlyList<string> Statuses { get; } = Enum.GetNames<DocumentStatus>();

    /// <inheritdoc />
    public IReadOnlyList<string> Roles { get; } = Enum.GetNames<ParticipantRole>();

    /// <inheritdoc />
    public IReadOnlyList<string> ParticipantStates { get; } = Enum.GetNames<SignerStatus>();

    /// <inheritdoc />
    public IReadOnlyList<string> EventTypes { get; } = Enum.GetNames<DocumentHistoryEventType>();

    /// <inheritdoc />
    public async Task<Result<PagedResult<DocumentSummaryDto>>> ListAsync(DocumentFilterDto filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = new ListDocumentsQuery
        {
            Scope = filter.Scope is { } scope ? Enum.Parse<DocumentScope>(scope) : null,
            Status = filter.Status is { } status ? Enum.Parse<DocumentStatus>(status) : null,
            TypeId = filter.TypeId,
            Search = filter.Search,
            CreatedFrom = filter.CreatedFrom,
            CreatedTo = filter.CreatedTo,
            Page = filter.Page,
            PageSize = filter.PageSize,
        };
        var found = await documents.HandleAsync(query, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var page = found.Value;
        return new PagedResult<DocumentSummaryDto>([.. page.Items.Select(ToSummary)], page.Page, page.PageSize, page.TotalCount);
    }

    /// <inheritdoc />
    public async Task<Result<DocumentCardDto>> GetAsync(Guid documentId, CancellationToken cancellationToken)
    {
        // A program reading the card is not its owner opening it: their notifications stay unread.
        var found = await document.HandleAsync(new GetDocumentQuery(documentId) { IsQuiet = true }, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var linked = await links.HandleAsync(new ListDocumentLinksQuery(documentId), cancellationToken);
        if (!linked.IsSuccess)
        {
            return linked.Error;
        }

        var card = found.Value;
        var me = currentUser.Id;
        return new DocumentCardDto(
            card.Id,
            card.RegistrationNumber,
            card.Title,
            card.Type.Id,
            card.Type.Name,
            card.Status.ToString(),
            card.Author.FullName,
            card.Unit.Name,
            card.CreatedAt,
            card.SubmittedAt,
            card.CompletedAt,
            [.. card.Stages.Select(s => ToStage(s, me))],
            [.. card.Signatures.Select(static s => new DocumentCardSignatureDto(s.UserName, s.SignedAt, s.Format.ToString(), s.Level))],
            card.AnnulledSignatures.Count,
            card.Tags,
            [.. linked.Value.Items.Select(static l => new DocumentCardLinkDto(l.DocumentId, l.Kind.ToString(), l.IsIncoming, l.RegistrationNumber, l.Title, l.Status.ToString()))],
            card.AnnexCount,
            card.MainDocument?.Id);
    }

    /// <inheritdoc />
    public async Task<Result<DocumentTimelineDto>> GetHistoryAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var found = await history.HandleAsync(new GetDocumentHistoryQuery(documentId), cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var events = found.Value.Events.Select(static e => new DocumentTimelineEventDto(e.Type.ToString(), e.Moment, e.Actor?.FullName, e.Position, e.SignaturesCount, e.DueAt));
        return new DocumentTimelineDto([.. events], found.Value.IsWhole, found.Value.IsTruncated);
    }

    /// <inheritdoc />
    public async Task<Result<DocumentProtocolDto>> GetVerificationAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var found = await verification.HandleAsync(new GetDocumentVerificationQuery(documentId), cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var protocol = found.Value;
        return new DocumentProtocolDto(
            protocol.RegistrationNumber,
            protocol.Title,
            protocol.File.Sha256,
            protocol.File.Size,
            protocol.MainDocumentNumber,
            [.. protocol.Signatures.Select(ToEvidence)],
            [.. protocol.AnnulledSignatures.Select(ToEvidence)]);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTypeNameDto>> ListTypesAsync(CancellationToken cancellationToken)
        => [.. (await types.HandleAsync(new ListDocumentTypesQuery(), cancellationToken)).Select(static t => new DocumentTypeNameDto(t.Id, t.Name, t.IsActive))];

    /// <inheritdoc />
    public async Task<IReadOnlyList<SavedRouteNameDto>> ListSavedRoutesAsync(CancellationToken cancellationToken)
        => [.. (await routes.HandleAsync(new ListSavedRoutesQuery(), cancellationToken)).Select(static r => new SavedRouteNameDto(r.Id, r.Name, r.IsShared))];

    /// <summary>
    /// A row of the register without what only its page needs.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The summary.</returns>
    private static DocumentSummaryDto ToSummary(DocumentListItemDto row)
        => new(
            row.Id,
            row.RegistrationNumber,
            row.Title,
            row.Type.Id,
            row.Type.Name,
            row.Status.ToString(),
            row.AuthorName,
            row.UnitName,
            row.CreatedAt,
            row.SubmittedAt,
            row.DueAt,
            row.AwaitedRole?.ToString(),
            row.SignedCount,
            row.SignersCount,
            row.Tags,
            row.AnnexCount);

    /// <summary>
    /// A stage without the comments of its people.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <param name="me">The person the document is read as.</param>
    /// <returns>The stage for another module.</returns>
    private static DocumentCardStageDto ToStage(DocumentStageDto stage, Guid? me)
        => new(
            stage.Number,
            stage.IsCurrent,
            stage.DaysLimit,
            stage.DueAt,
            [.. stage.Participants.Select(p => new DocumentCardParticipantDto(p.FullName, p.Position, p.Role.ToString(), p.Status.ToString(), p.DecidedAt, p.External is null && p.UserId == me))]);

    /// <summary>
    /// The evidence of a signature without the taxpayer number of its certificate.
    /// </summary>
    /// <param name="signature">The evidence.</param>
    /// <returns>The evidence for another module.</returns>
    private static DocumentProtocolSignatureDto ToEvidence(SignatureEvidenceDto signature)
        => new(
            signature.UserName,
            signature.Format.ToString(),
            signature.Level,
            signature.SignedAt,
            signature.TimeSource.ToString(),
            signature.Check.ToString(),
            signature.Certificate.IssuerName,
            signature.Certificate.SerialNumber,
            signature.SignedFileSha256,
            signature.AnnulmentReason?.ToString(),
            signature.AnnulledAt);
}
