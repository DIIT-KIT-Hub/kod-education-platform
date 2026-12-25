using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;

/// <summary>
/// <c>GET /api/v1/document-templates/all</c>.
/// </summary>
internal sealed class ListManagedDocumentTemplatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("all", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes);

    /// <summary>
    /// Lists every template of a type with the places its file holds, unknown ones apart.
    /// </summary>
    /// <param name="typeId">The type of documents.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates by name.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentTemplateDto>>> HandleAsync(
        Guid typeId,
        IRequestHandler<ListManagedDocumentTemplatesQuery, IReadOnlyList<DocumentTemplateDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListManagedDocumentTemplatesQuery(typeId), cancellationToken));
}
