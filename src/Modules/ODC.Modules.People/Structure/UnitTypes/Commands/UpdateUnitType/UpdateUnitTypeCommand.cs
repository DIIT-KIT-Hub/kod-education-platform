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
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Structure.Manage)]
public sealed record UpdateUnitTypeCommand(Guid Id, UnitTypeFormDto Type, string? Revision = null) : ICommand<Result>;
