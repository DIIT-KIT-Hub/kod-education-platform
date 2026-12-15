using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// Signs in with a recovery code (each works once). The pending sign-in is held while the code is checked and the code
/// is counted on the account before it is checked, like the authenticator's. Redeeming the code saves the account; a
/// save that races a parallel attempt is made again on the account as the database holds it, so a right code is never
/// counted as wrong and a code another request redeemed meanwhile stays used (review R1-V04).
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager (redeems the code).</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="saves">Saves the redemption again after a lost race.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CompleteSignInWithRecoveryCodeHandler(SignInManager<User> signInManager, UserManager<User> userManager, SignInFlow flow, AccountSaves saves, IAuditLogger audit) : IRequestHandler<CompleteSignInWithRecoveryCodeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CompleteSignInWithRecoveryCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var held = await flow.HoldAsync(cancellationToken);
        if (!held.IsSuccess)
        {
            return held.Error;
        }

        var pending = held.Value;
        var completed = false;
        try
        {
            if (pending.User is not { TwoFactorEnabled: true } user || !await signInManager.CanSignInAsync(user))
            {
                return SignInFlow.NoPendingSignIn();
            }

            var outcome = await flow.CheckAsync(pending, async () => (await saves.SaveAsync(user, RedeemAsync, cancellationToken)).Succeeded, cancellationToken);
            switch (outcome)
            {
                case SecondFactorOutcome.Right:
                    var signedIn = await flow.CompleteAsync(pending, rememberMe: false, "Пароль + резервний код", cancellationToken);
                    completed = signedIn.IsSuccess;
                    return signedIn;
                case SecondFactorOutcome.Ended:
                    return SignInFlow.NoPendingSignIn();
                case SecondFactorOutcome.LockedOut:
                    await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, SignInFlow.LockDetails(user, "Резервний код"), cancellationToken);
                    return SignInFlow.LockedOut();
                default:
                    await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний резервний код", cancellationToken);
                    return Error.Validation(Texts.T("Резервний код недійсний."));
            }
        }
        finally
        {
            if (!completed)
            {
                await flow.ReleaseAsync(pending);
            }
        }

        // Every attempt asks whether the sign-in still stands: one an administrator ended meanwhile uses no code up
        // (review R1-Z01).
        async Task<IdentityResult> RedeemAsync()
            => await flow.StandsAsync(pending) ? await userManager.RedeemTwoFactorRecoveryCodeAsync(pending.User, (request.Code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal)) : AccountSaves.Refused;
    }
}
