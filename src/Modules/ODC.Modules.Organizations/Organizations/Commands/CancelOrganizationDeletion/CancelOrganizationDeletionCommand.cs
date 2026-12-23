using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Organizations.Commands.CancelOrganizationDeletion;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The organization.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record CancelOrganizationDeletionCommand(Guid Id) : ICommand<Result>;
