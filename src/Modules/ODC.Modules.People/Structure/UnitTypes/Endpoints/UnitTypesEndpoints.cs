using ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;
using ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Structure.UnitTypes.Endpoints;

/// <summary>
/// The types of units every organization shares.
/// </summary>
internal static class UnitTypesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/unit-types</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapUnitTypes(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/unit-types")
            .WithTags("UnitTypes")
            .RequirePermission(Permissions.Structure.Manage)
            .MapEndpoint<ListUnitTypesEndpoint>()
            .MapEndpoint<GetUnitTypeEndpoint>()
            .MapEndpoint<CreateUnitTypeEndpoint>()
            .MapEndpoint<UpdateUnitTypeEndpoint>()
            .MapEndpoint<DeleteUnitTypeEndpoint>();
}
