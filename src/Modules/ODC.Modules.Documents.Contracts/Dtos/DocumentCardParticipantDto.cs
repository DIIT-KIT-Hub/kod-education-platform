namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A person of a stage and what they did.
/// </summary>
/// <param name="Name">The full name.</param>
/// <param name="Position">The primary position.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="State">What they have done.</param>
/// <param name="DecidedAt">When they did it.</param>
public sealed record DocumentCardParticipantDto(
    string Name,
    string? Position,
    string Role,
    string State,
    DateTimeOffset? DecidedAt);
