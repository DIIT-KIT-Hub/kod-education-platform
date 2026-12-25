using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.UpdateNonWorkingDay;

/// <summary>
/// Changes a day nobody works.
/// </summary>
/// <param name="Id">The row of the calendar.</param>
/// <param name="Day">The day.</param>
/// <param name="Name">Why nobody works.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record UpdateNonWorkingDayCommand(Guid Id, DateOnly Day, string Name) : ICommand<Result>;
