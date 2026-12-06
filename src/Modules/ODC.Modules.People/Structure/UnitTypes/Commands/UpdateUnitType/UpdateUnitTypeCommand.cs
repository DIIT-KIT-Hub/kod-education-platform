using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Type">The new data.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record UpdateUnitTypeCommand(Guid Id, UnitTypeFormDto Type) : ICommand<Result>;
