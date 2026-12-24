using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Backups.Commands.RequestBackup;

/// <summary>
/// The request.
/// </summary>
/// <param name="OrganizationId">The organization, or <see langword="null"/> for the platform.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record RequestBackupCommand(Guid? OrganizationId) : ICommand<Result<Guid>>;
