using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;

namespace ODC.Modules.Identity.Auth.Saml.Commands.CompleteSaml;

/// <summary>
/// <c>POST /api/v1/auth/sso/saml/acs</c>.
/// </summary>
internal sealed class CompleteSamlEndpoint : IEndpoint
{
    /// <summary>
    /// The largest request: the answer, encoded for a form, with its state.
    /// </summary>
    private const int MaxRequest = 512 * 1024;

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("saml/acs", HandleAsync)
            .AllowAnonymous()
            .LimitRequestSize(MaxRequest)
            .WithMetadata(
                new WithoutSignInAttribute(),
                new WithoutAntiforgeryAttribute("The page of the provider posts it. The answer counts only for the request this very browser sent, which an encrypted cookie of the cabinet names."));

    /// <summary>
    /// Takes the browser back from a SAML 2.0 provider. What stands for the antiforgery token here are the state and the request
    /// the answer names, both known only to the browser that asked.
    /// </summary>
    /// <param name="response">The answer, in base64.</param>
    /// <param name="state">The state of the request.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A redirect to the page of the second factor, or to the sign-in page with <c>?sso=</c> and one of
    /// <c>sso_failed</c>, <c>sso_no_account</c>, <c>sso_unavailable</c>.</returns>
    private static async Task<RedirectHttpResult> HandleAsync(
        [FromForm(Name = "SAMLResponse")] string? response,
        [FromForm(Name = "RelayState")] string? state,
        IRequestHandler<CompleteSamlCommand, string> handler,
        CancellationToken cancellationToken)
        => TypedResults.LocalRedirect(await handler.HandleAsync(new CompleteSamlCommand(response, state), cancellationToken));
}
