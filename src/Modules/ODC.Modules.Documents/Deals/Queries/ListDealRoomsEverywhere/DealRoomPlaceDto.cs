using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;

/// <summary>
/// A deal room the user is in, in any of the organizations they take part in.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="State">Where it is in its life.</param>
/// <param name="MyRole">What the user does in it.</param>
/// <param name="MemberCount">How many people are in it.</param>
/// <param name="ActiveAt">When something last happened to it.</param>
/// <param name="OrganizationId">The organization the room belongs to.</param>
/// <param name="OrganizationCode">The code of that organization (the room opens at <c>/o/{code}/deals/{id}</c>).</param>
/// <param name="OrganizationName">The name of that organization.</param>
public sealed record DealRoomPlaceDto(
    Guid Id,
    string Name,
    DealRoomState State,
    DealRoomRole MyRole,
    int MemberCount,
    DateTimeOffset ActiveAt,
    Guid OrganizationId,
    string OrganizationCode,
    string OrganizationName);
