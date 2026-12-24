using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CompleteSso;

/// <summary>
/// <c>GET /api/v1/auth/sso/callback</c>.
/// </summary>
internal sealed class CompleteSsoEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("callback", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute());

    /// <summary>
    /// Takes the browser back from a provider. What stands for the antiforgery token here is the state, which only the
    /// browser that asked can answer with.
    /// </summary>
    /// <param name="code">The code to exchange.</param>
    /// <param name="state">The state of the request.</param>
    /// <param name="error">The provider's refusal.</param>
    /// <param name="issuer">The issuer the answer names.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A redirect to the page of the second factor, or to the sign-in page with <c>?sso=</c> and one of
    /// <c>sso_failed</c>, <c>sso_no_account</c>, <c>sso_unavailable</c>.</returns>
    private static async Task<RedirectHttpResult> HandleAsync(
        string? code,
        string? state,
        string? error,
        [FromQuery(Name = "iss")] string? issuer,
        IRequestHandler<CompleteSsoCommand, string> handler,
        CancellationToken cancellationToken)
        => TypedResults.LocalRedirect(await handler.HandleAsync(new CompleteSsoCommand(code, state, error, issuer), cancellationToken));
}
