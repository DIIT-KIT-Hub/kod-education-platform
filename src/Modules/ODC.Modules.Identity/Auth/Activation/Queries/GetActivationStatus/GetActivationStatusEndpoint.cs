using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;

/// <summary>
/// <c>GET /api/v1/auth/activation</c>.
/// </summary>
internal sealed class GetActivationStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Gets the activation of this browser (after a reload of the page).
    /// </summary>
    /// <param name="activation">The activation engine (reads the cookie).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private static async Task<Results<Ok<ActivationStatusResponseDto>, ProblemHttpResult>> HandleAsync(
        AccountActivationService activation,
        IRequestHandler<GetActivationStatusQuery, ActivationStatus> handler,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (activation.ReadTicket(ActivationCookie.Read(request)) is not { } flow)
        {
            return AccountActivationService.NotStarted().ToProblem();
        }

        return TypedResults.Ok(ActivationStatusResponseDto.From(await handler.HandleAsync(new GetActivationStatusQuery(flow), cancellationToken)));
    }
}
