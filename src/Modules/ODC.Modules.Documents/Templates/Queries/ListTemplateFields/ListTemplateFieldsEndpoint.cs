using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Templates.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Queries.ListTemplateFields;

/// <summary>
/// <c>GET /api/v1/document-templates/fields</c>.
/// </summary>
internal sealed class ListTemplateFieldsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("fields", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes);

    /// <summary>
    /// Lists the places a template of a type may hold: the type's own fields and what every document has.
    /// </summary>
    /// <param name="typeId">The type of documents.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The places.</returns>
    private static async Task<Results<Ok<IReadOnlyList<TemplateFieldDto>>, ProblemHttpResult>> HandleAsync(
        Guid typeId,
        IRequestHandler<ListTemplateFieldsQuery, Result<IReadOnlyList<TemplateFieldDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTemplateFieldsQuery(typeId), cancellationToken)).ToOk();
}
