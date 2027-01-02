using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;

/// <summary>
/// The newest documents a lead may put into a deal room and has not yet.
/// </summary>
/// <param name="RoomId">The room.</param>
/// <param name="Search">A part of the title or the number.</param>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record ListDealRoomDocumentCandidatesQuery(Guid RoomId, string? Search) : IQuery<Result<IReadOnlyList<DealRoomDocumentCandidateDto>>>;
