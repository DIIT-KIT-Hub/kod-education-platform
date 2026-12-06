using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The type.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record DeleteUnitTypeCommand(Guid Id) : ICommand<Result>;
