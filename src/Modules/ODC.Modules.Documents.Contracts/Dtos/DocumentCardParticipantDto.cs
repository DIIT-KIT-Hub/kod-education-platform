namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A person of a stage and what they did.
/// </summary>
/// <param name="Name">The full name.</param>
/// <param name="Position">The primary position.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="State">What they have done.</param>
/// <param name="DecidedAt">When they did it.</param>
/// <param name="IsMe">Whether this is the person the documents are read as.</param>
public sealed record DocumentCardParticipantDto(
    string Name,
    string? Position,
    string Role,
    string State,
    DateTimeOffset? DecidedAt,
    bool IsMe);
