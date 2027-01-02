using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.Mcp;

/// <summary>
/// The documents a test of the protocol reads: one document, a list as long as the test says, and what was asked for.
/// </summary>
internal sealed class ScriptedDocuments : IDocumentReader
{
    /// <summary>
    /// The one document there is.
    /// </summary>
    public static readonly Guid Known = Guid.Parse("7f0c2f5e-41a5-4d5e-9d0b-0a8f4a4b1c01");

    /// <inheritdoc />
    public IReadOnlyList<string> Scopes { get; } = ["All", "AwaitingMe"];

    /// <inheritdoc />
    public IReadOnlyList<string> Statuses { get; } = ["Draft", "Signed"];

    /// <inheritdoc />
    public IReadOnlyList<string> Roles { get; } = ["Sign", "Approve"];

    /// <inheritdoc />
    public IReadOnlyList<string> ParticipantStates { get; } = ["Pending", "Signed"];

    /// <inheritdoc />
    public IReadOnlyList<string> EventTypes { get; } = ["Created", "Sent"];

    /// <summary>
    /// Gets or sets the title of every document.
    /// </summary>
    public string Title { get; set; } = "Наказ";

    /// <summary>
    /// Gets the last filter asked for.
    /// </summary>
    public DocumentFilterDto? Filter { get; private set; }

    /// <summary>
    /// Gets how many times anything was read.
    /// </summary>
    public int Reads { get; private set; }

    /// <inheritdoc />
    public Task<Result<PagedResult<DocumentSummaryDto>>> ListAsync(DocumentFilterDto filter, CancellationToken cancellationToken)
    {
        Reads++;
        Filter = filter;
        var row = new DocumentSummaryDto(Known, "2026/1", Title, Guid.Empty, "Наказ", "Signed", "Автор", "Відділ", DateTimeOffset.UnixEpoch, null, null, null, 0, 1, [], 0);
        return Task.FromResult<Result<PagedResult<DocumentSummaryDto>>>(new PagedResult<DocumentSummaryDto>([row], filter.Page, filter.PageSize, 1));
    }

    /// <inheritdoc />
    public Task<Result<DocumentCardDto>> GetAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Reads++;
        if (documentId != Known)
        {
            return Task.FromResult<Result<DocumentCardDto>>(Error.NotFound("Документ не знайдено."));
        }

        var card = new DocumentCardDto(Known, "2026/1", Title, Guid.Empty, "Наказ", "Signed", "Автор", "Відділ", DateTimeOffset.UnixEpoch, null, null, [], [], 0, [], [], 0, null);
        return Task.FromResult<Result<DocumentCardDto>>(card);
    }

    /// <inheritdoc />
    public Task<Result<DocumentTimelineDto>> GetHistoryAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Reads++;
        var events = Enumerable.Range(0, 60).Select(static i => new DocumentTimelineEventDto($"Event{i}", DateTimeOffset.UnixEpoch, null, null, null, null)).ToList();
        return Task.FromResult<Result<DocumentTimelineDto>>(new DocumentTimelineDto(events, true, false));
    }

    /// <inheritdoc />
    public Task<Result<DocumentProtocolDto>> GetVerificationAsync(Guid documentId, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult<Result<DocumentProtocolDto>>(new DocumentProtocolDto("2026/1", Title, "00", 1, null, [], []));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DocumentTypeNameDto>> ListTypesAsync(CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult<IReadOnlyList<DocumentTypeNameDto>>([new DocumentTypeNameDto(Guid.Empty, "Наказ", true)]);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SavedRouteNameDto>> ListSavedRoutesAsync(CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult<IReadOnlyList<SavedRouteNameDto>>([new SavedRouteNameDto(Guid.Empty, "Звичайний", true)]);
    }
}
