using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Where a browser that comes back from a provider lands, whatever the protocol: at the second factor, when the proved person
/// has an account, else at the sign-in page with one of three codes. The cabinet's second factor always follows; no session
/// begins here.
/// </summary>
/// <param name="accounts">Finds the account.</param>
/// <param name="signInManager">Opens the pending sign-in.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="throttle">Keeps repeated lines out of the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SsoLanding(
    SsoAccounts accounts,
    SignInManager<User> signInManager,
    IAuditLogger audit,
    LogThrottle throttle,
    ILogger<SsoLanding> logger)
{
    /// <summary>
    /// Opens the pending sign-in of a right password for the person a provider proved.
    /// </summary>
    /// <param name="provider">The provider with its domains.</param>
    /// <param name="identity">The proved person.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page to go on with.</returns>
    public async Task<string> OpenAsync(IdentityProvider provider, SsoIdentity identity, SsoCeremony ceremony, CancellationToken cancellationToken)
    {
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
    public string Refuse(SsoRefusal refusal, string reason, SsoCeremony? ceremony)
    {
        if (throttle.Count("sso-refused") is { } count)
        {
            LogRefused(logger, reason, count);
        }

        return SsoAddresses.Refused(refusal, ceremony);
    }

    /// <summary>
    /// Gives up a sign-in the cabinet itself failed to finish: the key that signs the pending sign-in made no signature, the
    /// database is busy, or something nobody foresaw. The browser itself opened the address, so the person lands on a page of
    /// the cabinet too (review R1-E04).
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="ceremony">The sign-in, when it is known.</param>
    /// <returns>The address.</returns>
    public string Abandon(Exception exception, SsoCeremony? ceremony)
    {
        if (throttle.Count("sso-unfinished") is { } count)
        {
            LogUnfinished(logger, count, exception);
        }

        return Refuse(SsoRefusal.Unavailable, exception is SigningKeyUnavailableException ? "key" : "failure", ceremony);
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
}
