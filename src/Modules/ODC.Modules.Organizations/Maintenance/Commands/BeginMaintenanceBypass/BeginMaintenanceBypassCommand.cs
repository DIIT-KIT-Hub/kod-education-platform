using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Commands.BeginMaintenanceBypass;

/// <summary>
/// Lets the administrator's own sign-in work in the cabinet during the maintenance under way. The answer is its window: the
/// endpoint writes the cookie for it.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record BeginMaintenanceBypassCommand : ICommand<Result<Guid>>;
