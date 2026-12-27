using ODC.Modules.Organizations.Maintenance.Commands.BeginMaintenanceBypass;
using ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;
using ODC.Modules.Organizations.Maintenance.Commands.EndMaintenance;
using ODC.Modules.Organizations.Maintenance.Commands.EndMaintenanceBypass;
using ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;
using ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;
using ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;
using ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Organizations.Maintenance.Endpoints;

/// <summary>
/// The maintenance of the whole cabinet (ADR 0011): its state, which anybody may ask for, and its administration.
/// </summary>
internal static class MaintenanceEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/maintenance</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapMaintenance(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup($"{ApiRoutes.Root}/maintenance")
            .WithTags("Maintenance")
            .WorksDuringMaintenance("The state of the maintenance and what manages it: a closed cabinet is opened again here.");
        group.MapEndpoint<GetMaintenanceStatusEndpoint>();

        // Everything but the state is a platform administrator's.
        group.MapGroup(string.Empty)
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .MapEndpoint<GetMaintenanceLimitsEndpoint>()
            .MapEndpoint<ListMaintenanceWindowsEndpoint>()
            .MapEndpoint<ScheduleMaintenanceEndpoint>()
            .MapEndpoint<ChangeMaintenanceEndpoint>()
            .MapEndpoint<EndMaintenanceEndpoint>()
            .MapEndpoint<BeginMaintenanceBypassEndpoint>()
            .MapEndpoint<EndMaintenanceBypassEndpoint>();
    }
}
