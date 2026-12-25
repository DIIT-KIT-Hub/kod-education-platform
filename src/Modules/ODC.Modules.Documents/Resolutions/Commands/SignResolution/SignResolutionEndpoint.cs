using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.SignResolution;

/// <summary>
/// <c>POST /api/v1/resolutions/{id}/signature</c>.
/// </summary>
internal sealed class SignResolutionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/signature", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentSignatures)
            .LimitRequestSize(SignResolutionRequestDto.MaxRequestLength);

    /// <summary>
    /// Takes the author's qualified signature of the cabinet's statement; a draft is given to its people by it. The document
    /// itself gets no signature.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The statement and its signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>resolution_statement_invalid</c> or a code of the signature check; 409 <c>concurrency</c>, <c>document_changed</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        SignResolutionRequestDto body,
        IRequestHandler<SignResolutionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignResolutionCommand(id, body.Token, body.Signature), cancellationToken)).ToNoContent();
}
