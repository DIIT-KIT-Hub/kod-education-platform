using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Dtos;

/// <summary>
/// A line of the timeline of a deal room: something that happened to the room, or to one of its documents.
/// </summary>
/// <param name="Moment">When.</param>
/// <param name="Kind">What happened to the room; <see langword="null"/> for an event of a document.</param>
/// <param name="DocumentEvent">What happened to the document; <see langword="null"/> for an event of the room.</param>
/// <param name="Actor">Who did it; nobody for what follows by itself.</param>
/// <param name="OnBehalfOf">The absent participant of the document the actor stood in for.</param>
/// <param name="Person">The person it is about: who was let in or taken out, who offered the file.</param>
/// <param name="DocumentId">The document, when the user may open it.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="FileName">The name of the offered file.</param>
public sealed record DealRoomTimelineItemDto(
    DateTimeOffset Moment,
    DealRoomEventKind? Kind,
    DocumentHistoryEventType? DocumentEvent,
    UserRefDto? Actor,
    string? OnBehalfOf,
    UserRefDto? Person,
    Guid? DocumentId,
    string? RegistrationNumber,
    string? Title,
    string? FileName);
