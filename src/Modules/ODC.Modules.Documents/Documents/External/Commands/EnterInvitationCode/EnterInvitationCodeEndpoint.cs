using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.EnterInvitationCode;

/// <summary>
/// <c>POST /api/v1/external-signing/code</c>.
/// </summary>
internal sealed class EnterInvitationCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("code", HandleAsync).RequireRateLimiting(ExternalRateLimitPolicies.ExternalCode);

    /// <summary>
    /// Begins a visit: the browser gets its cookie, the answer tells nothing.
    /// </summary>
    /// <param name="request">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="sessions">Writes the cookie.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing, or 404 whatever is wrong with the code.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        EnterInvitationCodeRequestDto request,
        IRequestHandler<EnterInvitationCodeCommand, Result<ExternalSession>> handler,
        ExternalSessions sessions,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new EnterInvitationCodeCommand(request.Code), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        sessions.Write(context, result.Value);
        return TypedResults.NoContent();
    }
}
