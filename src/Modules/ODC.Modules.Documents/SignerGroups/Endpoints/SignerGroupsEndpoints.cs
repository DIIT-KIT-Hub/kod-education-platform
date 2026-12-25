using ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Commands.DeleteSignerGroup;
using ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;
using ODC.Modules.Documents.SignerGroups.Queries.SearchGroupPeople;
using ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.SignerGroups.Endpoints;

/// <summary>
/// The groups of signers, and the search of whom a step of a route may be addressed to.
/// </summary>
internal static class SignerGroupsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/signer-groups</c> and <c>/api/v1/route-addressees</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSignerGroups(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/signer-groups")
            .WithTags("SignerGroups")
            .RequirePermission(Permissions.Documents.ManageRoutes)
            .MapEndpoint<ListSignerGroupsEndpoint>()
            .MapEndpoint<SearchGroupPeopleEndpoint>()
            .MapEndpoint<CreateSignerGroupEndpoint>()
            .MapEndpoint<UpdateSignerGroupEndpoint>()
            .MapEndpoint<DeleteSignerGroupEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/route-addressees")
            .WithTags("SignerGroups")
            .RequirePermission(Permissions.Documents.Create)
            .MapEndpoint<SearchRouteAddresseesEndpoint>();
    }
}
