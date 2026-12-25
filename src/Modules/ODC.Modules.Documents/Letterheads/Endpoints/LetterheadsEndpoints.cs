using ODC.Modules.Documents.Letterheads.Commands.CreateLetterhead;
using ODC.Modules.Documents.Letterheads.Commands.DeleteLetterhead;
using ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;
using ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;
using ODC.Modules.Documents.Letterheads.Queries.PreviewLetterhead;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Letterheads.Endpoints;

/// <summary>
/// The letterheads of the organization.
/// </summary>
internal static class LetterheadsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/letterheads</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapLetterheads(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/letterheads")
            .WithTags("Letterheads")
            .RequirePermission(Permissions.Documents.ManageTypes)
            .MapEndpoint<ListLetterheadsEndpoint>()
            .MapEndpoint<CreateLetterheadEndpoint>()
            .MapEndpoint<UpdateLetterheadEndpoint>()
            .MapEndpoint<DeleteLetterheadEndpoint>()
            .MapEndpoint<PreviewLetterheadEndpoint>();
}
