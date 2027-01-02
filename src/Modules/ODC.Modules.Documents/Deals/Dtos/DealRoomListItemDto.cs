using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Dtos;

/// <summary>
/// A deal room in a list.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="State">Where it is in its life.</param>
/// <param name="MyRole">What the user does in it; <see langword="null"/> for whoever only keeps the deals of its unit.</param>
/// <param name="MemberCount">How many people are in it.</param>
/// <param name="Counterparties">The names of its counterparties; none for a guest.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ActiveAt">When something last happened to it.</param>
public sealed record DealRoomListItemDto(
    Guid Id,
    string Name,
    DealRoomState State,
    DealRoomRole? MyRole,
    int MemberCount,
    IReadOnlyList<string> Counterparties,
    DateTimeOffset CreatedAt,
    DateTimeOffset ActiveAt);
