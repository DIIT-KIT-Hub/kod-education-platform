using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Commands.ComposeDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/composition</c>.
/// </summary>
internal sealed class ComposeDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/composition", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(CompositionRateLimitPolicies.DocumentCompositions);

    /// <summary>
    /// Makes the file of a document from its template or text (author only). A file whose content would be the same stays, with
    /// its signatures; a new one removes them.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file the document has now.</returns>
    private static async Task<Results<Ok<DocumentFileInfoDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ComposeDocumentCommand, Result<DocumentFileInfoDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ComposeDocumentCommand(id), cancellationToken)).ToOk();
}
