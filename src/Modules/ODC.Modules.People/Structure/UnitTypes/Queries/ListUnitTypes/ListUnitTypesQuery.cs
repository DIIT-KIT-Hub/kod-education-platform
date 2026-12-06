using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;

/// <summary>
/// The request.
/// </summary>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record ListUnitTypesQuery : IQuery<Result<IReadOnlyList<UnitTypeItemDto>>>;
