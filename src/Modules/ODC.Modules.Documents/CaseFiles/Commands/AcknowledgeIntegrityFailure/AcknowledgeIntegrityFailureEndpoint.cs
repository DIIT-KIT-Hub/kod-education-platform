using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;

/// <summary>
/// <c>POST /api/v1/document-integrity/{id}/acknowledgement</c>.
/// </summary>
internal sealed class AcknowledgeIntegrityFailureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acknowledgement", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Acknowledges a failed check: the readiness of the server counts it no more; the failure stays in the list and in the audit trail.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<AcknowledgeIntegrityFailureCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AcknowledgeIntegrityFailureCommand(id), cancellationToken)).ToNoContent();
}
