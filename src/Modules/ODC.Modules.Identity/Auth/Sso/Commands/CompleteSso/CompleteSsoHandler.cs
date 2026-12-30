using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;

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
/// <param name="accounts">Finds the account.</param>
/// <param name="signInManager">Opens the pending sign-in.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="throttle">Keeps repeated lines out of the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class CompleteSsoHandler(
    MasterDbContext db,
    SsoCeremonies ceremonies,
    SsoDirectory directory,
    SsoClient client,
    SsoTokens tokens,
    SsoSecrets secrets,
    SignInProviders providers,
    SsoAccounts accounts,
    SignInManager<User> signInManager,
    IAuditLogger audit,
    LogThrottle throttle,
    ILogger<CompleteSsoHandler> logger) : IRequestHandler<CompleteSsoCommand, string>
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
            return ceremony is null ? Refuse(SsoRefusal.Failed, "state", null) : await AnswerAsync(request, ceremony, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The key that signs the pending sign-in made no signature, the database is busy, or something nobody foresaw.
            if (throttle.Count("sso-unfinished") is { } count)
            {
                LogUnfinished(logger, count, exception);
            }

            return Refuse(SsoRefusal.Unavailable, exception is SigningKeyUnavailableException ? "key" : "failure", ceremony);
        }
    }

    /// <summary>
    /// Logs a refused answer of a provider.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">What was missing or wrong.</param>
    /// <param name="count">The refusals since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A sign-in at an identity provider was refused: {Reason} ({Count} refusals since the last line)")]
    private static partial void LogRefused(ILogger logger, string reason, int count);

    /// <summary>
    /// Logs an answer of a provider the cabinet failed to finish.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The failures since the last line.</param>
    /// <param name="exception">The newest failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A sign-in at an identity provider was not finished, and the person was sent back to the sign-in page ({Count} failures since the last line)")]
    private static partial void LogUnfinished(ILogger logger, int count, Exception exception);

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
            return Refuse(SsoRefusal.Failed, "answer", ceremony);
        }

        var provider = await db.IdentityProviders.AsNoTracking()
            .Include(static p => p.Domains)
            .FirstOrDefaultAsync(p => p.Id == ceremony.ProviderId && p.IsEnabled && p.Kind == IdentityProviderKind.OpenIdConnect, cancellationToken);
        if (provider is null)
        {
            return Refuse(SsoRefusal.Failed, "provider", ceremony);
        }

        if (await directory.FindAsync(provider.Issuer, cancellationToken) is not { } metadata)
        {
            return Refuse(SsoRefusal.Unavailable, "metadata", ceremony);
        }

        // One address takes the answers of every provider, so an answer that names its provider must name this one
        // (RFC 9207), and one that never does so is a mix-up when the provider always does.
        if (request.Issuer is null ? metadata.NamesIssuer : request.Issuer != provider.Issuer)
        {
            return Refuse(SsoRefusal.Failed, "issuer", ceremony);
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
            return Refuse(SsoRefusal.Unavailable, "secret", ceremony);
        }

        var exchange = await client.ExchangeAsync(metadata, provider.ClientIdentifier, secret, code, ceremony.Verifier, providers.RedirectUri, cancellationToken);
        if (exchange.IdToken is not { } token)
        {
            return Refuse(exchange.IsUnavailable ? SsoRefusal.Unavailable : SsoRefusal.Failed, "code", ceremony);
        }

        var check = await tokens.CheckAsync(token, provider, metadata, ceremony.Nonce, cancellationToken);
        if (check.Identity is not { } identity)
        {
            return Refuse(SsoRefusal.Failed, check.Problem ?? "token", ceremony);
        }

        var outcome = await accounts.FindAsync(provider, identity, cancellationToken);
        if (outcome.User is not { } user)
        {
            return Refuse(outcome.Refusal, "account", ceremony);
        }

        // The pending sign-in of a right password, with the same rules: the lock of the second factor stops it too, and the
        // authenticator is never skipped.
        var result = await signInManager.ExternalLoginSignInAsync(provider.LoginProvider, identity.Subject, isPersistent: false, bypassTwoFactor: false);
        if (!result.RequiresTwoFactor)
        {
            await audit.WriteAsync(
                result.IsLockedOut ? AuditActions.LockedOut : AuditActions.SignInFailed,
                user.Id,
                user.FullName,
                $"Вхід через «{provider.Name}»: {(result.IsLockedOut ? "спроба під час блокування" : "обліковий запис щойно змінено")}",
                CancellationToken.None);
            return Refuse(SsoRefusal.Failed, "sign-in", ceremony);
        }

        return SsoAddresses.Next(SignInFlow.NextStep(user).Next, ceremony);
    }

    /// <summary>
    /// Refuses the sign-in: a line in the log a minute at most (anybody can cause it), and the sign-in page with the code.
    /// </summary>
    /// <param name="refusal">What the page is told.</param>
    /// <param name="reason">What the log is told.</param>
    /// <param name="ceremony">The sign-in, when it is known.</param>
    /// <returns>The address.</returns>
    private string Refuse(SsoRefusal refusal, string reason, SsoCeremony? ceremony)
    {
        if (throttle.Count("sso-refused") is { } count)
        {
            LogRefused(logger, reason, count);
        }

        return SsoAddresses.Refused(refusal, ceremony);
    }
}
