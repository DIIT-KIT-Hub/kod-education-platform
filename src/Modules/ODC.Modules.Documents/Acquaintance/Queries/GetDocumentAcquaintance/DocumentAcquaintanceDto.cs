using ODC.Modules.Documents.Acquaintance.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetDocumentAcquaintance;

/// <summary>
/// The acquaintance with a document.
/// </summary>
/// <param name="CanStart">Whether the person may begin a round now.</param>
/// <param name="CanKeep">Whether the person keeps the rounds of the document: sees their sheets, reminds and closes.</param>
/// <param name="Mine">The person's own places in rounds, the newest first.</param>
/// <param name="Rounds">Every round, the newest first; empty for a person who does not keep them.</param>
public sealed record DocumentAcquaintanceDto(bool CanStart, bool CanKeep, IReadOnlyList<MyAcquaintanceDto> Mine, IReadOnlyList<AcquaintanceRoundDto> Rounds);
