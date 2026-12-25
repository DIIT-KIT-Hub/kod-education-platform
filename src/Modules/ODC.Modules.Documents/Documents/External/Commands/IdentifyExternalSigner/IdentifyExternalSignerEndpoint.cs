using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;

/// <summary>
/// <c>POST /api/v1/external-signing/identification</c>.
/// </summary>
internal sealed class IdentifyExternalSignerEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("identification", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentSignatures)
            .LimitRequestSize(IdentifyExternalSignerRequestDto.MaxRequestLength);

    /// <summary>
    /// Lets the invited person in.
    /// </summary>
    /// <param name="request">The signed statement.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="sessions">Writes the cookie.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing, or the refusal.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IdentifyExternalSignerRequestDto request,
        IRequestHandler<IdentifyExternalSignerCommand, Result<ExternalSession>> handler,
        ExternalSessions sessions,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new IdentifyExternalSignerCommand(request.Challenge, request.Signature), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        sessions.Write(context, result.Value);
        return TypedResults.NoContent();
    }
}
