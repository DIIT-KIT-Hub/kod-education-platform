using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// Verifies the code (wrong codes count toward the lockout), enables the second factor and signs in. The pending sign-in
/// is held while the code is checked and redeemed before the authenticator is enabled, so it completes once (review I1). The
/// key stays in the pending sign-in until its first right code: a wrong one leaves nothing on the account (review SF-8).
/// Enabling the authenticator gives the account a new security stamp: the sign-in goes on with the stamp this very request
/// set, and every step before it only while the account has the stamp the password step was bound to (review R1-Z01).
/// After an administrator's reset the code e-mailed to the account's address comes first (audit AUTH-02).
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="saves">Saves the account again after a parallel attempt changed it (review R1-V04).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EnrollAuthenticatorHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    SignInFlow flow,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    ILogger<EnrollAuthenticatorHandler> logger) : IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>>
{
    /// <inheritdoc />
    public async Task<Result<RecoveryCodesResponseDto>> HandleAsync(EnrollAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var held = await flow.HoldAsync(cancellationToken);
        if (!held.IsSuccess)
        {
            return held.Error;
        }

        var completed = false;
        try
        {
            var result = await EnrollAsync(held.Value, request, cancellationToken);
            completed = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!completed)
            {
                await flow.ReleaseAsync(held.Value);
            }
        }
    }

    /// <summary>
    /// Logs an enrolment that ended without a session because the signing key made no signature.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The signing key made no signature after the authenticator of account {UserId} was connected: the recovery codes were handed out and no session began")]
    private static partial void LogWithoutSession(ILogger logger, Guid userId);

    /// <summary>
    /// Checks the code of the held pending sign-in and enrolls the authenticator.
    /// </summary>
    /// <param name="pending">The held sign-in.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recovery codes, or an error.</returns>
    private async Task<Result<RecoveryCodesResponseDto>> EnrollAsync(PendingSecondFactor pending, EnrollAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        if (pending.User is not { TwoFactorEnabled: false } user || !await signInManager.CanSignInAsync(user))
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return SignInFlow.LockedOut();
        }

        if (await flow.NeedsMailboxProofAsync(user))
        {
            return SignInFlow.EmailCodeRequired();
        }

        if (await flow.ReadAuthenticatorDraftAsync() is not { } key)
        {
            return SignInFlow.NoPendingSignIn();
        }

        // Counted on the account before the code is checked, like every second factor (review R1-Q01).
        var code = SignInFlow.NormalizeCode(request.Code);
        long? step = null;
        var outcome = await flow.CheckAsync(
            pending,
            () =>
            {
                step = flow.FindFirstStep(key, code);
                return Task.FromResult(step is not null);
            },
            cancellationToken);
        if (outcome == SecondFactorOutcome.LockedOut)
        {
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, SignInFlow.LockDetails(user, "Підключення автентифікатора"), cancellationToken);
            return SignInFlow.LockedOut();
        }

        if (outcome == SecondFactorOutcome.Wrong)
        {
            return Error.Validation(Texts.T("Код неправильний. Перевірте час на телефоні та спробуйте наступний код."));
        }

        // The check may have read the account again (review R1-Y01: it changed since the password step): a sign-in ended
        // meanwhile, or an account whose authenticator another sign-in enrolled meanwhile, enrolls nothing here. Then the
        // pending sign-in ends: its token is redeemed, and a request that lost the race to another one (or whose token
        // expired since the hold) is told there is no pending sign-in before the authenticator is enabled or a session
        // issued (review R1-Q05: it answered 500).
        if (outcome == SecondFactorOutcome.Ended || user.TwoFactorEnabled || !await flow.StandsAsync(pending) || !await flow.EndPendingAsync())
        {
            return SignInFlow.NoPendingSignIn();
        }

        // Both saves are made again after a race with a parallel attempt (review R1-V04), and a save that still fails
        // issues no session (review R1-Y05: their results were ignored, so the owner was signed in with the second factor
        // off or without recovery codes). The pending sign-in is over by then: the owner signs in again.
        // Each attempt decides on the account as it is: ended meanwhile or enrolled by another sign-in (review R1-Z03) —
        // nothing is enabled then. The key the code was checked against, the step it used up and the enabling are one save.
        // Neither takes the request's token: the pending sign-in is used up, so a client that hung up would leave an
        // authenticator without recovery codes (review R1-C01).
        var enabled = await saves.SaveAsync(
            user,
            async () =>
            {
                outbox.Discard();
                audit.Discard();
                if (user.TwoFactorEnabled || !await flow.StandsAsync(pending))
                {
                    return AccountSaves.Refused;
                }

                // The entry and the notice go with the change itself (audit AUTH-03); the first authenticator of a new account
                // tells its owner nothing they do not know.
                user.ForgetAuthenticatorReset();
                audit.AddFor(AuditActions.AuthenticatorEnrolled, user.Id, user.FullName);
                if (outbox.IsEnabled && user.LastSignInAt is not null)
                {
                    outbox.Enqueue(AccountSecurityEmails.AuthenticatorConnected(user, replaced: false, emailOptions.Value.SiteUrl));
                }

                await flow.SetAuthenticatorAsync(user, key, step!.Value, CancellationToken.None);
                return await userManager.SetTwoFactorEnabledAsync(user, true);
            },
            CancellationToken.None);
        if (!enabled.Succeeded)
        {
            outbox.Discard();
            audit.Discard();
            return AccountSaves.IsConflict(enabled) ? Error.Concurrency() : SignInFlow.NoPendingSignIn();
        }

        // The stamp the enrolment itself just set is the one the sign-in stands on from here.
        pending = pending with { Stamp = user.SecurityStamp! };
        IEnumerable<string> codes = [];
        var issued = await saves.SaveAsync(
            user,
            async () =>
            {
                if (!await flow.StandsAsync(pending))
                {
                    return AccountSaves.Refused;
                }

                // Identity answers null only when its save of the new codes failed.
                codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
                return codes.Any() ? IdentityResult.Success : AccountSaves.Conflict;
            },
            CancellationToken.None);
        if (!issued.Succeeded)
        {
            return AccountSaves.IsConflict(issued) ? Error.Concurrency() : SignInFlow.NoPendingSignIn();
        }

        try
        {
            if (!await flow.IssueAsync(pending, request.RememberMe))
            {
                return SignInFlow.NoPendingSignIn();
            }
        }
        catch (SigningKeyUnavailableException)
        {
            // The authenticator is connected and its recovery codes are saved, but the signing key made no signature for
            // the session (review R1-D02: the answer was 503 and the codes, shown this once only, were lost). The person
            // gets the codes and signs in again with the password and the new authenticator; no sign-in is recorded, since
            // none began.
            LogWithoutSession(logger, user.Id);
            return new RecoveryCodesResponseDto([.. codes]);
        }

        await flow.RecordSignInAsync(pending, "новий автентифікатор");
        return new RecoveryCodesResponseDto([.. codes]);
    }
}
