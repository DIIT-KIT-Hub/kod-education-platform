using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The type.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record GetUnitTypeQuery(Guid Id) : IQuery<Result<UnitTypeItemDto>>;
