namespace ODC.Modules.Documents.Documents.History.Dtos;

/// <summary>
/// The history of a document.
/// </summary>
/// <param name="Events">The events, the newest first.</param>
/// <param name="IsWhole">Whether these are all the kinds of events; a participant reads only the sending, the signatures, the
/// refusals and the completion since they were put on the route.</param>
/// <param name="IsTruncated">Whether earlier events were left out because there are too many.</param>
public sealed record DocumentHistoryDto(IReadOnlyList<DocumentHistoryEventDto> Events, bool IsWhole, bool IsTruncated);
