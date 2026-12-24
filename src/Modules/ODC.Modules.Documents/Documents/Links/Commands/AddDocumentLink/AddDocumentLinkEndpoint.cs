using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;

/// <summary>
/// <c>POST /api/v1/documents/{id}/links</c>.
/// </summary>
internal sealed class AddDocumentLinkEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/links", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentLinks);

    /// <summary>
    /// Links a draft or a rejected document (author only) to another document the user sees (409
    /// <c>document_link_exists</c>).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The other document and the kind of the link.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the link.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        DocumentLinkRequestDto body,
        IRequestHandler<AddDocumentLinkCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddDocumentLinkCommand(id, body.DocumentId, body.Kind!.Value), cancellationToken))
            .ToCreated(link => $"{ApiRoutes.Root}/documents/{id}/links/{link}");
}
