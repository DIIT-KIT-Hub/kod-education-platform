using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// A deal room as the current user finds it.
/// </summary>
/// <param name="Room">The tracked room with its counterparties.</param>
/// <param name="Place">The user's place in it, or <see langword="null"/> for whoever only keeps the deals of its unit.</param>
/// <param name="MayLead">Whether the user changes the room.</param>
/// <param name="UserId">The user.</param>
internal sealed record DealRoomView(DealRoom Room, DealRoomMember? Place, bool MayLead, Guid UserId);
