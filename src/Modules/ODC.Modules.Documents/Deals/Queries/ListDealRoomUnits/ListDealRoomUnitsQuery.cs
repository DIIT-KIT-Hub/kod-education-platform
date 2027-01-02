using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomUnits;

/// <summary>
/// The units the current user may open a deal room in: those whose deals they keep.
/// </summary>
[RequirePermission(Permissions.Deals.Manage)]
public sealed record ListDealRoomUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
