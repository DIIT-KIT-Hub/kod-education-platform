using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Dtos;

/// <summary>
/// The place of the current user in a round.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="State">Whether the round still asks.</param>
/// <param name="StartedBy">Who started it.</param>
/// <param name="StartedAt">When.</param>
/// <param name="DueAt">The end of its last day, if there is one.</param>
/// <param name="Note">What the people are told.</param>
/// <param name="RequiresSignature">Whether the acknowledgement is signed.</param>
/// <param name="AcknowledgedAt">When the person acknowledged the document, if they did.</param>
public sealed record MyAcquaintanceDto(
    Guid RoundId,
    AcquaintanceRoundState State,
    UserRefDto StartedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? DueAt,
    string? Note,
    bool RequiresSignature,
    DateTimeOffset? AcknowledgedAt);
