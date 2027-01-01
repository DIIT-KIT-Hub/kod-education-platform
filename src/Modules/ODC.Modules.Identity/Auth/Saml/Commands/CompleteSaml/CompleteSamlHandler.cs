using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Saml.Commands.CompleteSaml;

/// <summary>
/// Takes the answer of a SAML 2.0 provider in the place of a right password: checks that this browser asked for it, checks the
/// answer and opens the very pending sign-in a password opens (<see cref="SsoLanding"/>). Nobody is asked anything on the way:
/// the certificates are the provider's settings.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="ceremonies">What this browser asked.</param>
/// <param name="assertions">Checks the answer.</param>
/// <param name="redemptions">The assertions that were accepted.</param>
/// <param name="providers">What the slices of the providers share.</param>
/// <param name="landing">Opens the pending sign-in, or refuses it.</param>
internal sealed class CompleteSamlHandler(
    MasterDbContext db,
    SsoCeremonies ceremonies,
    SamlAssertions assertions,
    TwoFactorRedemptions redemptions,
    SignInProviders providers,
    SsoLanding landing) : IRequestHandler<CompleteSamlCommand, string>
{
    /// <summary>
    /// The longest state that is read.
    /// </summary>
    private const int StateMaxLength = 256;

    /// <inheritdoc />
    public async Task<string> HandleAsync(CompleteSamlCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        SsoCeremony? ceremony = null;
        try
        {
            ceremony = request.State is { Length: <= StateMaxLength } state ? await ceremonies.TakePostedAsync(state, cancellationToken) : null;
            return ceremony is null ? landing.Refuse(SsoRefusal.Failed, "state", null) : await AnswerAsync(request, ceremony, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return landing.Abandon(exception, ceremony);
        }
    }

    /// <summary>
    /// The name an assertion is used up by: an identifier is the provider's own, of any length.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="assertion">The identifier of the assertion.</param>
    /// <returns>The name.</returns>
    private static string KeyOf(IdentityProvider provider, string assertion)
        => "saml:" + Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes($"{provider.Id:N}\n{assertion}")));

    /// <summary>
    /// Checks the answer to the sign-in this browser began.
    /// </summary>
    /// <param name="request">The answer.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page to go on with.</returns>
    private async Task<string> AnswerAsync(CompleteSamlCommand request, SsoCeremony ceremony, CancellationToken cancellationToken)
    {
        var provider = await db.IdentityProviders.AsNoTracking()
            .Include(static p => p.Domains)
            .FirstOrDefaultAsync(p => p.Id == ceremony.ProviderId && p.IsEnabled && p.Kind == IdentityProviderKind.Saml, cancellationToken);
        if (provider is null)
        {
            return landing.Refuse(SsoRefusal.Failed, "provider", ceremony);
        }

        var check = assertions.Check(request.Response, provider, SamlRequests.IdOf(ceremony), providers.SamlService);
        if (check.Identity is not { } identity || check.AssertionId is not { } assertion)
        {
            return landing.Refuse(SsoRefusal.Failed, check.Problem ?? "answer", ceremony);
        }

        // The ceremony is used up already, and no other one's request is named in the assertion, so this is the second of two
        // locks: an assertion opens one sign-in whatever happens to the first.
        return await redemptions.RedeemAsync(KeyOf(provider, assertion), SsoCeremonies.EndOf(ceremony), cancellationToken)
            ? await landing.OpenAsync(provider, identity, ceremony, cancellationToken)
            : landing.Refuse(SsoRefusal.Failed, "replay", ceremony);
    }
}
