using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.History.Dtos;

/// <summary>
/// One event of a document's history.
/// </summary>
/// <param name="Type">What happened.</param>
/// <param name="Moment">When.</param>
/// <param name="Actor">Who did it (none for what follows by itself, and for a person without a profile here).</param>
/// <param name="Position">The primary position of the actor, if they hold one here.</param>
/// <param name="Reason">Why signatures were annulled.</param>
/// <param name="SignaturesCount">How many signatures were annulled, or the number of the skipped stage.</param>
/// <param name="DueAt">The new deadline, when it was moved.</param>
/// <param name="Note">Why the deadline was moved, in the words of whoever moved it.</param>
/// <param name="OnBehalfOf">The absent participant the actor stood in for; of a replacement, who was replaced.</param>
/// <param name="ReplacedBy">Who was put in their place.</param>
public sealed record DocumentHistoryEventDto(
    DocumentHistoryEventType Type,
    DateTimeOffset Moment,
    UserRefDto? Actor,
    string? Position,
    AnnulmentReason? Reason,
    int? SignaturesCount,
    DateTimeOffset? DueAt,
    string? Note,
    string? OnBehalfOf,
    string? ReplacedBy);
