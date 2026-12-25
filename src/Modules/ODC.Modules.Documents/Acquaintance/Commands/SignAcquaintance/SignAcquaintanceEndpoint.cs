using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/signature</c>.
/// </summary>
internal sealed class SignAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/signature", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentSignatures)
            .LimitRequestSize(SignAcquaintanceRequestDto.MaxRequestLength);

    /// <summary>
    /// Acknowledges the document with a qualified signature of the cabinet's statement. The document itself gets no signature.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The round, the statement and its signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>acquaintance_statement_invalid</c> or a code of the signature check.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        SignAcquaintanceRequestDto body,
        IRequestHandler<SignAcquaintanceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignAcquaintanceCommand(id, body.RoundId!.Value, body.Token, body.Signature), cancellationToken)).ToNoContent();
}
