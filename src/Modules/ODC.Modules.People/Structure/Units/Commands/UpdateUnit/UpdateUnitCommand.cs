using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Commands.UpdateUnit;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The unit.</param>
/// <param name="Unit">The new data.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record UpdateUnitCommand(Guid Id, SaveUnitCommand Unit) : ICommand<Result>;
