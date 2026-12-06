using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Commands.CreateUnit;

/// <summary>
/// The request.
/// </summary>
/// <param name="Unit">The new unit.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record CreateUnitCommand(UnitFormDto Unit) : ICommand<Result<Guid>>;
