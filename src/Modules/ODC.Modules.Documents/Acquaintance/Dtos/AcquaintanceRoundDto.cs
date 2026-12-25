using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Dtos;

/// <summary>
/// A round of acquaintance with its numbers.
/// </summary>
/// <param name="Id">The round.</param>
/// <param name="State">Whether it still asks.</param>
/// <param name="StartedBy">Who started it.</param>
/// <param name="StartedAt">When.</param>
/// <param name="DueAt">The end of its last day, if there is one.</param>
/// <param name="Note">What the people are told.</param>
/// <param name="RequiresSignature">Whether an acknowledgement is signed.</param>
/// <param name="ClosedAt">When it was closed.</param>
/// <param name="CompletedAt">When the last of its people acknowledged the document.</param>
/// <param name="Recipients">How many people it has.</param>
/// <param name="Acknowledged">How many of them acknowledged the document.</param>
public sealed record AcquaintanceRoundDto(
    Guid Id,
    AcquaintanceRoundState State,
    UserRefDto StartedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? DueAt,
    string? Note,
    bool RequiresSignature,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? CompletedAt,
    int Recipients,
    int Acknowledged);
