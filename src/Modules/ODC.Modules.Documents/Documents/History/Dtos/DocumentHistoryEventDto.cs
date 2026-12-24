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
/// <param name="SignaturesCount">How many signatures were annulled.</param>
public sealed record DocumentHistoryEventDto(
    DocumentHistoryEventType Type,
    DateTimeOffset Moment,
    UserRefDto? Actor,
    string? Position,
    AnnulmentReason? Reason,
    int? SignaturesCount);
