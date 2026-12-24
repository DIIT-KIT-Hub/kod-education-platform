using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/links/{linkId}</c>.
/// </summary>
internal sealed class RemoveDocumentLinkEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/links/{linkId:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentLinks);

    /// <summary>
    /// Removes a link made from a draft or a rejected document (author only).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="linkId">The link.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid linkId,
        IRequestHandler<RemoveDocumentLinkCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveDocumentLinkCommand(id, linkId), cancellationToken)).ToNoContent();
}
