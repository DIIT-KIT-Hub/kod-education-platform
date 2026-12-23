using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;

/// <summary>
/// <c>POST /api/v1/auth/activation</c>.
/// </summary>
internal sealed class StartActivationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.Activation);

    /// <summary>
    /// Sends a one-time code to the e-mail when it belongs to an account waiting for activation. The answer is the
    /// same for every address, so the endpoint does not reveal which accounts exist.
    /// </summary>
    /// <param name="start">The e-mail.</param>
    /// <param name="activation">The activation engine (reads the cookie this browser already holds).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="request">The request.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private static async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> HandleAsync(
        ActivationStartRequestDto start,
        AccountActivationService activation,
        IRequestHandler<StartActivationCommand, Result<ActivationStart>> handler,
        HttpRequest request,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new StartActivationCommand(start.Email, activation.ReadTicket(ActivationCookie.Read(request))), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        ActivationCookie.Write(response, result.Value.Ticket);
        return TypedResults.Ok(ActivationStatusResponseDto.From(result.Value.Status));
    }
}
