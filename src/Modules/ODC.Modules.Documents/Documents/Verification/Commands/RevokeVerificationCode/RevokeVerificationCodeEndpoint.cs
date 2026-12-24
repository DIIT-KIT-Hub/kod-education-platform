using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/verification-code</c>.
/// </summary>
internal sealed class RevokeVerificationCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/verification-code", HandleAsync)
            .RequireRateLimiting(VerificationRateLimitPolicies.DocumentVerificationCodes);

    /// <summary>
    /// Revokes the code as the document's author or as one who manages documents (else 403).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RevokeVerificationCodeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeVerificationCodeCommand(id), cancellationToken)).ToNoContent();
}
