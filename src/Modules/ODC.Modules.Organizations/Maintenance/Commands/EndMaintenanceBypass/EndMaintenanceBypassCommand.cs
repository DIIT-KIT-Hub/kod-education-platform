using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenanceBypass;

/// <summary>
/// Ends the bypass of the administrator's own sign-in.
/// </summary>
/// <param name="WindowId">The window whose bypass was on (the endpoint reads the cookie); nothing when none was.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record EndMaintenanceBypassCommand(Guid? WindowId) : ICommand<Result>;
