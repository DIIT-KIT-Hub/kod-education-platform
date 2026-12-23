using ODC.Modules.People.Structure.Units.Commands.CreateUnit;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Queries.GetUnit;
using ODC.Modules.People.Structure.Units.Queries.GetUnitTree;
using ODC.Modules.People.Structure.Units.Queries.ListUnitOptions;
using ODC.Modules.People.Structure.Units.Queries.ListUnits;
using ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Structure.Units.Endpoints;

/// <summary>
/// The structure of the organization: the tree of units and the people in them.
/// </summary>
internal static class OrganizationUnitsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/organization-units</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapOrganizationUnits(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/organization-units")
            .WithTags("OrganizationUnits")
            .RequirePermission(Permissions.Structure.View)
            .MapEndpoint<GetUnitTreeEndpoint>()
            .MapEndpoint<ListUnitsEndpoint>()
            .MapEndpoint<ListUnitOptionsEndpoint>()
            .MapEndpoint<GetUnitEndpoint>()
            .MapEndpoint<ListUnitStaffEndpoint>()
            .MapEndpoint<CreateUnitEndpoint>()
            .MapEndpoint<UpdateUnitEndpoint>();
}
