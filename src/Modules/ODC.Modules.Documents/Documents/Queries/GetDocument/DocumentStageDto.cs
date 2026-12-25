using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A stage of a document's route: its participants act in parallel.
/// </summary>
/// <param name="Number">The 1-based number.</param>
/// <param name="IsCurrent">Whether the document is on this stage now.</param>
/// <param name="Participants">The participants in the author's order.</param>
/// <param name="DaysLimit">How many calendar days the participants have from the moment the stage opens, if it has a
/// deadline.</param>
/// <param name="DueAt">The deadline of the current stage, moved or not (<see langword="null"/> without one and for the
/// other stages).</param>
/// <param name="Addressees">The positions and groups the stage is addressed to; the people of those the route has reached
/// are among the participants.</param>
/// <param name="Conditions">The conditions the stage is on the route by; a guest is told none.</param>
public sealed record DocumentStageDto(
    int Number,
    bool IsCurrent,
    IReadOnlyList<DocumentParticipantDto> Participants,
    int? DaysLimit,
    DateTimeOffset? DueAt,
    IReadOnlyList<StageAddresseeDto> Addressees,
    IReadOnlyList<StageConditionDto> Conditions);
