using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;

/// <summary>
/// The newest backups of everything.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record GetBackupStatusQuery : IQuery<Result<BackupStatusDto>>;
