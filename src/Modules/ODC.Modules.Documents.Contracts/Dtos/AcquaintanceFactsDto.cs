namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What other modules may know of a round of acquaintance.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="StartedById">Who started the round.</param>
/// <param name="IsOpen">Whether the round still asks people.</param>
/// <param name="DueAt">The end of its last day, if there is one.</param>
/// <param name="Batches">How many batches of people it has.</param>
/// <param name="Recipients">How many people it has.</param>
/// <param name="CompletedAt">When the last of them acknowledged the document.</param>
public sealed record AcquaintanceFactsDto(
    Guid RoundId,
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    Guid StartedById,
    bool IsOpen,
    DateTimeOffset? DueAt,
    int Batches,
    int Recipients,
    DateTimeOffset? CompletedAt);
