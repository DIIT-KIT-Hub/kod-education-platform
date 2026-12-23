using ODC.Modules.Organizations.Organizations.Commands.CancelOrganizationDeletion;
using ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;
using ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;
using ODC.Modules.Organizations.Organizations.Commands.RotateOrganizationPasswords;
using ODC.Modules.Organizations.Organizations.Commands.SuspendOrganization;
using ODC.Modules.Organizations.Organizations.Queries.GetOrganization;
using ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Organizations.Organizations.Endpoints;

/// <summary>
/// The organizations of the cabinet and their life cycle (creating one is creating a top-level unit).
/// </summary>
internal static class OrganizationsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/organizations</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapOrganizations(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/organizations")
            .WithTags("Organizations")
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .MapEndpoint<ListOrganizationsEndpoint>()
            .MapEndpoint<GetOrganizationEndpoint>()
            .MapEndpoint<SuspendOrganizationEndpoint>()
            .MapEndpoint<ResumeOrganizationEndpoint>()
            .MapEndpoint<RotateOrganizationPasswordsEndpoint>()
            .MapEndpoint<CancelOrganizationDeletionEndpoint>()
            .MapEndpoint<DeleteOrganizationEndpoint>();
}
