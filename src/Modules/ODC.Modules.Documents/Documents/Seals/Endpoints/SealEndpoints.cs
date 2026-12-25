using ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;
using ODC.Modules.Documents.Documents.Seals.Queries.ListSealUsers;
using ODC.Modules.Documents.Documents.Seals.Queries.ListSealUses;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Seals.Endpoints;

/// <summary>
/// The journal of the uses of the organization's electronic seal.
/// </summary>
internal static class SealEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/seal-uses</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSeals(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents/seal-uses")
            .WithTags("Seals")
            .RequirePermission(Permissions.Documents.Seal, Permissions.Audit.View)
            .MapEndpoint<ListSealUsesEndpoint>()
            .MapEndpoint<ListSealUsersEndpoint>()
            .MapEndpoint<ExportSealUsesEndpoint>();
}
