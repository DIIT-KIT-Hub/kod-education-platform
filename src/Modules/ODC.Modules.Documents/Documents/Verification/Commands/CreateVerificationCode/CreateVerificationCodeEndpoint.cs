using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;

/// <summary>
/// <c>POST /api/v1/documents/{id}/verification-code</c>.
/// </summary>
internal sealed class CreateVerificationCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/verification-code", HandleAsync)
            .RequireRateLimiting(VerificationRateLimitPolicies.DocumentVerificationCodes);

    /// <summary>
    /// Creates the code of a signed document (else 409 <c>verification_unsigned</c>); a document that has one keeps it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The code.</returns>
    private static async Task<Results<Ok<DocumentVerificationCodeDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<CreateVerificationCodeCommand, Result<DocumentVerificationCodeDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateVerificationCodeCommand(id), cancellationToken)).ToOk();
}
