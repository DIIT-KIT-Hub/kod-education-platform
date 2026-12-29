using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.RelayVisitorMessage;

/// <summary>
/// <c>GET</c> and <c>POST /api/v1/public-signing/eusign/proxy</c>.
/// </summary>
internal sealed class RelayVisitorMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapMethods("proxy", [HttpMethods.Get, HttpMethods.Post], HandleAsync)
            .RequireRateLimiting(SigningRateLimitPolicies.VisitorEuSignProxy)
            .LimitRequestSize(VisitorRelay.MaxBodyLength)
            .WithLongAnswer()
            .WorksWhileReadOnly("the signing library asks the providers through it for a file that stays in the browser; nothing is kept");

    /// <summary>
    /// Passes a message of the signing library of somebody without an account to a server of a provider: by the rules of the
    /// signed-in people's relay (<see cref="EuSignRelay"/>), with the lane and the limits of the visitors.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="clientFactory">The HTTP client factory.</param>
    /// <param name="options">The signing options.</param>
    /// <param name="trustList">The current trust list.</param>
    /// <param name="antiforgery">Checks the antiforgery token.</param>
    /// <param name="visitors">What the visitors share.</param>
    /// <returns>The provider's answer.</returns>
    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IHttpClientFactory clientFactory,
        IOptions<SigningOptions> options,
        TrustListStore trustList,
        IAntiforgery antiforgery,
        VisitorRelay visitors)
        => visitors.TryCount(context)
            ? await EuSignRelay.HandleAsync(context, clientFactory, options, trustList, antiforgery, visitors.Lane, visitors.Logger)
            : new Error("relay_busy", Texts.T("Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину."), ErrorType.Unavailable).ToProblem();
}
