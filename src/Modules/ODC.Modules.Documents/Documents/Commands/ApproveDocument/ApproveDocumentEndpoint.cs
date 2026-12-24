using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.ApproveDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/approval</c>.
/// </summary>
internal sealed class ApproveDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/approval", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Approves the document (a participant asked to approve it, on their stage).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The sending decided on and a comment.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ApprovalRequestDto body,
        IRequestHandler<ApproveDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ApproveDocumentCommand(id, body.SubmittedAt!.Value, body.Comment), cancellationToken)).ToNoContent();
}
