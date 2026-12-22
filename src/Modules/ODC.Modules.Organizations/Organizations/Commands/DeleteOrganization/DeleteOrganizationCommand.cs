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
/// <param name="AtOnce">Whether to delete it now instead of after the days of grace (<c>Organizations:DeletionGraceDays</c>).</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record DeleteOrganizationCommand(Guid Id, string? Confirmation, bool AtOnce = false) : ICommand<Result>;
