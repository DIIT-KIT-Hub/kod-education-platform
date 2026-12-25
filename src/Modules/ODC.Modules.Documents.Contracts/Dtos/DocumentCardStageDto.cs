namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A stage of a document's route.
/// </summary>
/// <param name="Number">Its number.</param>
/// <param name="IsCurrent">Whether the document waits in it now.</param>
/// <param name="DaysLimit">How many days it may take.</param>
/// <param name="DueAt">Its deadline, while it is the current one.</param>
/// <param name="Participants">The people of the stage.</param>
public sealed record DocumentCardStageDto(
    int Number,
    bool IsCurrent,
    int? DaysLimit,
    DateTimeOffset? DueAt,
    IReadOnlyList<DocumentCardParticipantDto> Participants);
