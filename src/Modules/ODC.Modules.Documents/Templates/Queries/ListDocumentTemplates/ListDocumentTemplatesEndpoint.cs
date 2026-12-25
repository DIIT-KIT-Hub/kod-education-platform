using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// <c>GET /api/v1/document-templates</c>.
/// </summary>
internal sealed class ListDocumentTemplatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Create);

    /// <summary>
    /// Lists the templates an author may make a document of a type from.
    /// </summary>
    /// <param name="typeId">The type of documents.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates by name.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentTemplateOptionDto>>> HandleAsync(
        Guid typeId,
        IRequestHandler<ListDocumentTemplatesQuery, IReadOnlyList<DocumentTemplateOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListDocumentTemplatesQuery(typeId), cancellationToken));
}
