namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What happened to a document, as far as its reader may know.
/// </summary>
/// <param name="Events">The events, the newest first.</param>
/// <param name="IsWhole">Whether the reader is told everything, or only what a participant is.</param>
/// <param name="IsTruncated">Whether older events were left out.</param>
public sealed record DocumentTimelineDto(
    IReadOnlyList<DocumentTimelineEventDto> Events,
    bool IsWhole,
    bool IsTruncated);
