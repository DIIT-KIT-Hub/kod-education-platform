using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMemberCandidates;

/// <summary>
/// The people a lead may let into a deal room in a role and has not yet (at least two letters of a name or an e-mail).
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Term">The search text.</param>
/// <param name="Role">The role they would have: only people of the organization who keep deals lead a room.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record ListDealRoomMemberCandidatesQuery(Guid RoomId, string Term, DealRoomRole Role = DealRoomRole.Member) : IQuery<Result<IReadOnlyList<UserLookupItemDto>>>;
