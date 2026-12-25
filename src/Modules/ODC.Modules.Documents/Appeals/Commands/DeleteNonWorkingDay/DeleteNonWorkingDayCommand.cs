using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.DeleteNonWorkingDay;

/// <summary>
/// Takes a day out of the calendar.
/// </summary>
/// <param name="Id">The row of the calendar.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record DeleteNonWorkingDayCommand(Guid Id) : ICommand<Result>;
