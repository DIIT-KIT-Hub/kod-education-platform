using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;

/// <summary>
/// A person in a deal room.
/// </summary>
/// <param name="User">The person.</param>
/// <param name="Position">Their position, or the organizations of a guest.</param>
/// <param name="IsGuest">Whether they are from another organization.</param>
/// <param name="Role">What they do in the room.</param>
/// <param name="JoinedAt">Since when they are in it.</param>
/// <param name="AdmittedBy">Who let them in.</param>
public sealed record DealRoomMemberDto(UserRefDto User, string? Position, bool IsGuest, DealRoomRole Role, DateTimeOffset JoinedAt, UserRefDto AdmittedBy);
