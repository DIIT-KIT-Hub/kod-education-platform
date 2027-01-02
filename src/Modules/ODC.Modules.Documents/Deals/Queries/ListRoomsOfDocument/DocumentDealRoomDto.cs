using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;

/// <summary>
/// A deal room a document lies in.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Name">Its name.</param>
/// <param name="State">Where it is in its life.</param>
/// <param name="AddedAt">When the document was put there.</param>
/// <param name="ShowsDraft">Whether its members see the document while it is a draft nobody sent.</param>
/// <param name="CanOpen">Whether the user may open the room.</param>
public sealed record DocumentDealRoomDto(Guid RoomId, string Name, DealRoomState State, DateTimeOffset AddedAt, bool ShowsDraft, bool CanOpen);
