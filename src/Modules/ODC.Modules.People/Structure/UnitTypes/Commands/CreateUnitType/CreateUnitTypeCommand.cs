using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;

/// <summary>
/// The request.
/// </summary>
/// <param name="Type">The new type.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record CreateUnitTypeCommand(UnitTypeFormDto Type) : ICommand<Result<Guid>>;
