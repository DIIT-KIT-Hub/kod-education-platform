using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The scheme <see cref="ExternalSignerDefaults.AuthenticationScheme"/>: a request to one of the addresses of
/// <see cref="ExternalSurface"/> is authenticated by the cookie of an invitation. The identity has no account and no
/// permission; whether the invitation still stands is asked of the database by every address (<see cref="ExternalDesk"/>).
/// </summary>
/// <param name="options">The options of the scheme.</param>
/// <param name="logger">The loggers.</param>
/// <param name="encoder">The encoder.</param>
/// <param name="sessions">Reads the cookie.</param>
/// <param name="jwt">The issuer of the cabinet's identities.</param>
internal sealed class ExternalAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ExternalSessions sessions,
    IOptions<JwtOptions> jwt) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>
    /// How the audit trail names whoever holds a code and has not proved who they are.
    /// </summary>
    internal const string UnprovenName = "Особа з кодом запрошення";

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!ExternalSurface.Allows(Request.Method, Context.GetEndpoint()) || sessions.Read(Context) is not { } session)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var issuer = jwt.Value.Issuer;
        List<(string Type, string Value)> claims =
        [
            // The antiforgery token is bound to it; it is no «sub», so nothing takes the invitation for an account.
            (ClaimTypes.NameIdentifier, $"external:{session.InvitationId:D}"),
            (AppClaimTypes.FullName, session.ProvenAs ?? UnprovenName),
            (ExternalSignerDefaults.InvitationClaim, session.InvitationId.ToString()),
            (ExternalSignerDefaults.OrganizationClaim, session.OrganizationId.ToString()),
        ];
        var identity = new ClaimsIdentity(
            claims.Select(c => new Claim(c.Type, c.Value, ClaimValueTypes.String, issuer, issuer)),
            ExternalSignerDefaults.AuthenticationScheme,
            AppClaimTypes.FullName,
            roleType: null);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }

    /// <inheritdoc />
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        => ExternalDesk.Closed().ToProblem().ExecuteAsync(Context);

    /// <inheritdoc />
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => ExternalDesk.Closed().ToProblem().ExecuteAsync(Context);
}
