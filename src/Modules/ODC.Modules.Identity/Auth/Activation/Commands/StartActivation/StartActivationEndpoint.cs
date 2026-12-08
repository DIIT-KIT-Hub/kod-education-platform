using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Endpoints;
using ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;

/// <summary>
/// <c>GET</c>, <c>POST</c> and <c>DELETE /api/v1/auth/activation</c>.
/// </summary>
internal sealed class StartActivationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var activation = ActivationApi.MapActivation(api);
        activation.MapGet(string.Empty, GetStatusAsync);
        activation.MapPost(string.Empty, StartAsync).RequireRateLimiting(ActivationApi.RateLimitPolicy);
        activation.MapDelete(string.Empty, Cancel);
    }

    /// <summary>
    /// Gets the activation of this browser (after a reload of the page).
    /// </summary>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="request">The HTTP request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private static async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> GetStatusAsync(
        AccountActivationService activation,
        IRequestHandler<GetActivationStatusQuery, ActivationStatus> handler,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (ActivationApi.CurrentFlow(request, activation) is not { } flow)
        {
            return ActivationApi.NoActivation().ToProblem();
        }

        return TypedResults.Ok(ActivationApi.ToResponse(await handler.HandleAsync(new GetActivationStatusQuery(flow), cancellationToken)));
    }

    /// <summary>
    /// Sends a one-time code to the e-mail when it belongs to an account waiting for activation. The answer is the
    /// same for every address, so the endpoint does not reveal which accounts exist.
    /// </summary>
    /// <param name="start">The e-mail.</param>
    /// <param name="activation">The activation engine (reads the cookie this browser already holds).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="request">The HTTP request.</param>
    /// <param name="response">The HTTP response (the activation cookie).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private static async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> StartAsync(
        ActivationStartRequestDto start,
        AccountActivationService activation,
        IRequestHandler<StartActivationCommand, Result<ActivationStart>> handler,
        HttpRequest request,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new StartActivationCommand(start.Email, ActivationApi.CurrentFlow(request, activation)), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        ActivationApi.WriteCookie(response, result.Value.Ticket);
        return TypedResults.Ok(ActivationApi.ToResponse(result.Value.Status));
    }

    /// <summary>
    /// Forgets the activation of this browser (to start over with another e-mail).
    /// </summary>
    /// <param name="response">The HTTP response.</param>
    /// <returns>204.</returns>
    private static NoContent Cancel(HttpResponse response)
    {
        ActivationApi.DeleteCookie(response);
        return TypedResults.NoContent();
    }
}
