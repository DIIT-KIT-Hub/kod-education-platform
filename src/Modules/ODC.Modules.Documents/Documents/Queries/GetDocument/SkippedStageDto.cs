namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A stage the document does not go along: it did not meet the conditions of the stage as it was sent.
/// </summary>
/// <param name="Number">The 1-based number on the whole route, the skipped stages counted.</param>
/// <param name="Places">Whom the stage would have asked.</param>
/// <param name="Reasons">The conditions that were not met.</param>
public sealed record SkippedStageDto(int Number, IReadOnlyList<SkippedPlaceDto> Places, IReadOnlyList<SkipReasonDto> Reasons);
