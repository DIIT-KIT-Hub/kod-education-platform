using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acknowledgement</c>.
/// </summary>
internal sealed class AcknowledgeDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acknowledgement", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Confirms that the person has read the document (a participant asked to, on their stage).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The sending decided on.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AcknowledgementRequestDto body,
        IRequestHandler<AcknowledgeDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AcknowledgeDocumentCommand(id, body.SubmittedAt!.Value), cancellationToken)).ToNoContent();
}
