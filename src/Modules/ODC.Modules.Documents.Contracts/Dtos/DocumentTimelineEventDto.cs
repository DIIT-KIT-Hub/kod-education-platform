namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// An event of a document's history, without the texts people wrote.
/// </summary>
/// <param name="Type">What happened.</param>
/// <param name="Moment">When.</param>
/// <param name="Actor">Who did it.</param>
/// <param name="Position">Their primary position.</param>
/// <param name="SignaturesCount">How many signatures it concerned.</param>
/// <param name="DueAt">The deadline it set.</param>
public sealed record DocumentTimelineEventDto(
    string Type,
    DateTimeOffset Moment,
    string? Actor,
    string? Position,
    int? SignaturesCount,
    DateTimeOffset? DueAt);
