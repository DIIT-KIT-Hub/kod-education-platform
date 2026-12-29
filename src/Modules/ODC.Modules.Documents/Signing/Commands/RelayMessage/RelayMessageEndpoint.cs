using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Commands.RelayMessage;

/// <summary>
/// <c>GET</c> and <c>POST /api/v1/eusign/proxy</c>.
/// </summary>
internal sealed class RelayMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapMethods("proxy", [HttpMethods.Get, HttpMethods.Post], HandleAsync)
            .RequireRateLimiting(SigningRateLimitPolicies.EuSignProxy)
            .LimitRequestSize(EuSignRelay.MaxBodyLength)
            .WithLongAnswer()
            .WorksWhileReadOnly("the signing library asks the providers through it, also to verify a signature; nothing is kept");

    /// <summary>
    /// Passes a message of the signing library to a server of a provider (<see cref="EuSignRelay"/>). It binds nothing of the
    /// request: the relay reads the body itself, within its own deadline and memory.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="clientFactory">The HTTP client factory.</param>
    /// <param name="options">The signing options.</param>
    /// <param name="trustList">The current trust list.</param>
    /// <param name="antiforgery">Checks the antiforgery token.</param>
    /// <param name="lane">The server's lane of the exchanges held in memory.</param>
    /// <param name="loggerFactory">Makes the logger of the relay's own category.</param>
    /// <returns>The provider's answer.</returns>
    private static Task<IResult> HandleAsync(
        HttpContext context,
        IHttpClientFactory clientFactory,
        IOptions<SigningOptions> options,
        TrustListStore trustList,
        IAntiforgery antiforgery,
        RelayLane lane,
        ILoggerFactory loggerFactory)
        => EuSignRelay.HandleAsync(context, clientFactory, options, trustList, antiforgery, lane, loggerFactory.CreateLogger(EuSignRelay.LogCategory));
}
