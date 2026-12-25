using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.CreateNonWorkingDay;

/// <summary>
/// Adds a day nobody works.
/// </summary>
/// <param name="Day">The day.</param>
/// <param name="Name">Why nobody works.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record CreateNonWorkingDayCommand(DateOnly Day, string Name) : ICommand<Result<Guid>>;
