using ODC.Modules.Organizations.Backups.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Backups.Queries.ListBackups;

/// <summary>
/// The backups, newest first unless another order is asked for.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListBackupsQuery : PageRequest, IQuery<Result<PagedResult<BackupRunDto>>>
{
    /// <summary>
    /// Gets the organization whose backups to show.
    /// </summary>
    public Guid? OrganizationId { get; init; }

    /// <summary>
    /// Gets whether to show only the backups of the platform.
    /// </summary>
    public bool? Platform { get; init; }
}
