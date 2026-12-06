using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The organization.</param>
/// <param name="Confirmation">The organization's code typed again.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record DeleteOrganizationCommand(Guid Id, string? Confirmation) : ICommand<Result>;
