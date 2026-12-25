using ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Annulment.Endpoints;

/// <summary>
/// The annulment of a completed document by agreement of its parties.
/// </summary>
internal static class AnnulmentEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/{id}/annulment</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAnnulment(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<StartAnnulmentEndpoint>();
}
