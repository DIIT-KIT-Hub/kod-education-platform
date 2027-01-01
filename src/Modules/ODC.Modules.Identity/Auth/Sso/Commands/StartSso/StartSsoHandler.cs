using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.StartSso;

/// <summary>
/// Makes the address of the provider the browser goes to: the authorization code flow with PKCE (RFC 9700 §2.1.1), a state and
/// a nonce of 256 random bits each; of a SAML provider an authentication request (Web Browser SSO, begun here alone). Nobody is named: the person says who they are at the provider.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="directory">What the providers tell of themselves.</param>
/// <param name="ceremonies">Keeps the state in the browser.</param>
/// <param name="providers">What the slices of the providers share.</param>
internal sealed class StartSsoHandler(MasterDbContext db, SsoDirectory directory, SsoCeremonies ceremonies, SignInProviders providers)
    : IRequestHandler<StartSsoCommand, Result<SsoStartDto>>
{
    /// <inheritdoc />
    public async Task<Result<SsoStartDto>> HandleAsync(StartSsoCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = await db.IdentityProviders.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.ProviderId && p.IsEnabled && p.Kind != IdentityProviderKind.Directory, cancellationToken);
        if (provider is null)
        {
            return Error.NotFound();
        }

        if (provider.Kind == IdentityProviderKind.Saml)
        {
            // Nothing is asked of the provider itself: what it has to say, the administrator entered.
            var asked = ceremonies.Begin(provider.Id, request.ReturnUrl, request.RememberMe, isPosted: true);
            return new SsoStartDto(SamlRequests.AddressOf(provider, asked, providers.SamlService));
        }

        if (await directory.FindAsync(provider.Issuer, cancellationToken) is not { } metadata)
        {
            return new Error(SsoAddresses.UnavailableCode, Texts.T("Провайдер входу зараз не відповідає. Спробуйте пізніше або увійдіть із паролем."), ErrorType.Unavailable);
        }

        var ceremony = ceremonies.Begin(provider.Id, request.ReturnUrl, request.RememberMe);
        var query = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["response_type"] = "code",
            ["client_id"] = provider.ClientIdentifier,
            ["redirect_uri"] = providers.RedirectUri,
            ["scope"] = "openid email",
            ["state"] = ceremony.State,
            ["nonce"] = ceremony.Nonce,
            ["code_challenge"] = SsoCeremonies.ChallengeOf(ceremony.Verifier),
            ["code_challenge_method"] = "S256",
        };
        return new SsoStartDto(QueryHelpers.AddQueryString(metadata.AuthorizationEndpoint.AbsoluteUri, query));
    }
}
