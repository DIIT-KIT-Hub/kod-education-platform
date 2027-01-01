using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CompleteSso;

/// <summary>
/// Takes the answer of a provider in the place of a right password: checks that this browser asked for it, exchanges the code,
/// checks the token and opens the very pending sign-in a password opens. The cabinet's second factor follows; no session
/// begins here. Whatever fails leads to the sign-in page with one of three codes, a failure of the cabinet's own too: the
/// browser itself opens this address, and a problem document would leave the person on a page without a way on (review R1-E04).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="ceremonies">What this browser asked.</param>
/// <param name="directory">What the providers tell of themselves.</param>
/// <param name="client">Exchanges the code.</param>
/// <param name="tokens">Checks the token.</param>
/// <param name="secrets">The secrets of the providers.</param>
/// <param name="providers">What the slices of the providers share.</param>
/// <param name="landing">Opens the pending sign-in, or refuses it.</param>
internal sealed class CompleteSsoHandler(
    MasterDbContext db,
    SsoCeremonies ceremonies,
    SsoDirectory directory,
    SsoClient client,
    SsoTokens tokens,
    SsoSecrets secrets,
    SignInProviders providers,
    SsoLanding landing) : IRequestHandler<CompleteSsoCommand, string>
{
    /// <summary>
    /// The longest value of the provider's answer that is read.
    /// </summary>
    private const int MaxLength = 4096;

    /// <inheritdoc />
    public async Task<string> HandleAsync(CompleteSsoCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        SsoCeremony? ceremony = null;
        try
        {
            ceremony = request.State is { Length: <= MaxLength } state ? await ceremonies.TakeAsync(state, cancellationToken) : null;
            return ceremony is null ? landing.Refuse(SsoRefusal.Failed, "state", null) : await AnswerAsync(request, ceremony, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return landing.Abandon(exception, ceremony);
        }
    }

    /// <summary>
    /// Checks the answer to the sign-in this browser began.
    /// </summary>
    /// <param name="request">The answer.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page to go on with.</returns>
    private async Task<string> AnswerAsync(CompleteSsoCommand request, SsoCeremony ceremony, CancellationToken cancellationToken)
    {
        // A person who gave up at the provider, or was refused there.
        if (!string.IsNullOrEmpty(request.Error) || request.Code is not { Length: > 0 and <= MaxLength } code)
        {
            return landing.Refuse(SsoRefusal.Failed, "answer", ceremony);
        }

        var provider = await db.IdentityProviders.AsNoTracking()
            .Include(static p => p.Domains)
            .FirstOrDefaultAsync(p => p.Id == ceremony.ProviderId && p.IsEnabled && p.Kind == IdentityProviderKind.OpenIdConnect, cancellationToken);
        if (provider is null)
        {
            return landing.Refuse(SsoRefusal.Failed, "provider", ceremony);
        }

        if (await directory.FindAsync(provider.Issuer, cancellationToken) is not { } metadata)
        {
            return landing.Refuse(SsoRefusal.Unavailable, "metadata", ceremony);
        }

        // One address takes the answers of every provider, so an answer that names its provider must name this one
        // (RFC 9207), and one that never does so is a mix-up when the provider always does.
        if (request.Issuer is null ? metadata.NamesIssuer : request.Issuer != provider.Issuer)
        {
            return landing.Refuse(SsoRefusal.Failed, "issuer", ceremony);
        }

        return await ExchangeAsync(provider, metadata, code, ceremony, cancellationToken);
    }

    /// <summary>
    /// Exchanges the code and signs the person in to the first step.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="metadata">Its metadata.</param>
    /// <param name="code">The code.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page to go on with.</returns>
    private async Task<string> ExchangeAsync(IdentityProvider provider, SsoMetadata metadata, string code, SsoCeremony ceremony, CancellationToken cancellationToken)
    {
        if (secrets.Read(provider) is not { } secret)
        {
            return landing.Refuse(SsoRefusal.Unavailable, "secret", ceremony);
        }

        var exchange = await client.ExchangeAsync(metadata, provider.ClientIdentifier, secret, code, ceremony.Verifier, providers.RedirectUri, cancellationToken);
        if (exchange.IdToken is not { } token)
        {
            return landing.Refuse(exchange.IsUnavailable ? SsoRefusal.Unavailable : SsoRefusal.Failed, "code", ceremony);
        }

        var check = await tokens.CheckAsync(token, provider, metadata, ceremony.Nonce, cancellationToken);
        if (check.Identity is not { } identity)
        {
            return landing.Refuse(SsoRefusal.Failed, check.Problem ?? "token", ceremony);
        }

        return await landing.OpenAsync(provider, identity, ceremony, cancellationToken);
    }
}
