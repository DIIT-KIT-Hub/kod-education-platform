using ODC.Modules.Organizations.Backups.Commands.RequestBackup;
using ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;
using ODC.Modules.Organizations.Backups.Queries.ListBackups;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Organizations.Backups.Endpoints;

/// <summary>
/// The backups of the platform and of the organizations. Restoring one is the operator's command alone.
/// </summary>
internal static class BackupsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/backups</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapBackups(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/backups")
            .WithTags("Backups")
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .MapEndpoint<ListBackupsEndpoint>()
            .MapEndpoint<GetBackupStatusEndpoint>()
            .MapEndpoint<RequestBackupEndpoint>();
}
