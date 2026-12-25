using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance</c>.
/// </summary>
internal sealed class ConfirmAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Confirms that the person has read the document. A second request changes nothing.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The round and the file that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 409 <c>document_changed</c>, <c>acquaintance_closed</c>, <c>acquaintance_signature_required</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ConfirmAcquaintanceRequestDto body,
        IRequestHandler<ConfirmAcquaintanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmAcquaintanceCommand(id, body.RoundId!.Value, body.FileSha256), cancellationToken)).ToNoContent();
}
