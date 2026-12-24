using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeclineApproval;

/// <summary>
/// <c>POST /api/v1/documents/{id}/approval-refusal</c>.
/// </summary>
internal sealed class DeclineApprovalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/approval-refusal", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Declines to approve the document; it goes back to its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The sending decided on and the reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ApprovalRefusalRequestDto body,
        IRequestHandler<DeclineApprovalCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeclineApprovalCommand(id, body.SubmittedAt!.Value, body.Reason), cancellationToken)).ToNoContent();
}
