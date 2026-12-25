using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;

namespace ODC.Modules.Documents.Documents.History.Services;

/// <summary>
/// An event of a document's history before its actor is named.
/// </summary>
/// <param name="Type">What happened.</param>
/// <param name="Moment">When.</param>
/// <param name="ActorId">Who did it.</param>
/// <param name="Reason">Why signatures were annulled.</param>
/// <param name="Count">How many signatures were annulled.</param>
/// <param name="DueAt">The new deadline, when it was moved.</param>
/// <param name="Note">Why it was moved.</param>
/// <param name="OnBehalfOf">The absent participant the actor stood in for; of a replacement, who was replaced.</param>
/// <param name="ReplacedBy">Who was put in their place.</param>
internal sealed record HistoryEvent(
    DocumentHistoryEventType Type,
    DateTimeOffset Moment,
    Guid? ActorId,
    AnnulmentReason? Reason = null,
    int? Count = null,
    DateTimeOffset? DueAt = null,
    string? Note = null,
    Guid? OnBehalfOf = null,
    Guid? ReplacedBy = null);
