using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// <c>GET /api/v1/verification/{code}</c>.
/// </summary>
internal sealed class VerifyDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{code}", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute())
            .RequireRateLimiting(VerificationRateLimitPolicies.DocumentVerifications);

    /// <summary>
    /// Returns the public facts of a document, the same to everybody. Whatever leads nowhere — an unknown organization, a
    /// suspended one, an unknown or revoked code, a text that is no code — answers one and the same 404
    /// <c>verification_not_found</c>.
    /// </summary>
    /// <param name="request">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    private static async Task<Results<Ok<VerifiedDocumentDto>, ProblemHttpResult>> HandleAsync(
        [AsParameters] VerifyDocumentRequestDto request,
        IRequestHandler<VerifyDocumentQuery, Result<VerifiedDocumentDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new VerifyDocumentQuery(request.Code), cancellationToken)).ToOk();
}
