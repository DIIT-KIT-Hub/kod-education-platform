using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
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
/// is held while the code is checked and redeemed before the authenticator is enabled, so it completes once (review I1).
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
internal sealed class EnrollAuthenticatorHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    SignInFlow flow,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions) : IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>>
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

        // The key of this pending sign-in goes to the account now; it is enabled only after the right code. (A save that
        // races a parallel attempt fails on the concurrency stamp the attempt changed: it never writes a count back.)
        if (await flow.UseAuthenticatorDraftAsync(pending, cancellationToken) is not { } key)
        {
            return SignInFlow.NoPendingSignIn();
        }

        // Counted on the account before the code is checked, like every second factor (review R1-Q01).
        var code = SignInFlow.NormalizeCode(request.Code);
        var outcome = await flow.CheckAsync(pending, () => userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, code), cancellationToken);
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
        // Each attempt decides on the account as it is: ended meanwhile, enrolled by another sign-in, or holding another
        // sign-in's draft key (its owner's code was checked against the key of this one) — nothing is enabled then.
        var enabled = await saves.SaveAsync(
            user,
            async () =>
            {
                outbox.Discard();
                audit.Discard();
                if (user.TwoFactorEnabled || !await flow.StandsAsync(pending) || await userManager.GetAuthenticatorKeyAsync(user) != key)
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

                return await userManager.SetTwoFactorEnabledAsync(user, true);
            },
            cancellationToken);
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
            cancellationToken);
        if (!issued.Succeeded)
        {
            return AccountSaves.IsConflict(issued) ? Error.Concurrency() : SignInFlow.NoPendingSignIn();
        }

        if (!await flow.IssueAsync(pending, request.RememberMe))
        {
            return SignInFlow.NoPendingSignIn();
        }

        await flow.RecordSignInAsync(user, "Пароль + новий автентифікатор", cancellationToken);
        return new RecoveryCodesResponseDto([.. codes]);
    }
}
