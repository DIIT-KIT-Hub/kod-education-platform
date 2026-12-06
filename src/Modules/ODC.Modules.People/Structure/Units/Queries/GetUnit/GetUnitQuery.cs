using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnit;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The unit.</param>
[RequirePermission(Permissions.Structure.View)]
public sealed record GetUnitQuery(Guid Id) : IQuery<Result<UnitDetailsDto>>;
