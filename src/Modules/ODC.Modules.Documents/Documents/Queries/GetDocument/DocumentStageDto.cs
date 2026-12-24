namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A stage of a document's route: its participants act in parallel.
/// </summary>
/// <param name="Number">The 1-based number.</param>
/// <param name="IsCurrent">Whether the document is on this stage now.</param>
/// <param name="Participants">The participants in the author's order.</param>
public sealed record DocumentStageDto(int Number, bool IsCurrent, IReadOnlyList<DocumentParticipantDto> Participants);
