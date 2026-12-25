using ODC.Modules.Documents.Composition.Commands.ComposeDocument;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Composition.Endpoints;

/// <summary>
/// The files the cabinet makes itself: from a template or from a text written in the cabinet.
/// </summary>
internal static class CompositionEndpoints
{
    /// <summary>
    /// Maps the addresses of the composition under <c>/api/v1/documents</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapComposition(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.Create)
            .MapEndpoint<ComposeDocumentEndpoint>();
}
