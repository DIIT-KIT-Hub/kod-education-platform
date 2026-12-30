using ODC.Modules.People.Structure.Units.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Commands.UpdateUnit;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The unit.</param>
/// <param name="Unit">The new data.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record UpdateUnitCommand(Guid Id, UnitFormDto Unit, string? Revision = null) : ICommand<Result>;
