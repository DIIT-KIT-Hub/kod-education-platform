using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// Signs in with the authenticator code. The pending sign-in is held while the code is checked, so parallel requests
/// with two valid codes cannot both complete it (review I1), and the code is counted on the account before it is
/// checked, so no number of parallel requests or pending sign-ins checks more codes than the lockout allows (review
/// R1-Q01).
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager (checks the code).</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CompleteSignInWithAuthenticatorHandler(SignInManager<User> signInManager, UserManager<User> userManager, SignInFlow flow, IAuditLogger audit) : IRequestHandler<CompleteSignInWithAuthenticatorCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CompleteSignInWithAuthenticatorCommand request, CancellationToken cancellationToken)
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

            var code = SignInFlow.NormalizeCode(request.Code);
            var outcome = await flow.CheckAsync(pending, () => userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, code), cancellationToken);
            switch (outcome)
            {
                case SecondFactorOutcome.Right:
                    var signedIn = await flow.CompleteAsync(pending, request.RememberMe, "Пароль + автентифікатор", cancellationToken);
                    completed = signedIn.IsSuccess;
                    return signedIn;
                case SecondFactorOutcome.Ended:
                    return SignInFlow.NoPendingSignIn();
                case SecondFactorOutcome.LockedOut:
                    await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, SignInFlow.LockDetails(user), cancellationToken);
                    return SignInFlow.LockedOut();
                default:
                    await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код автентифікатора", cancellationToken);
                    return Error.Validation(Texts.T("Код неправильний або вже недійсний. Спробуйте наступний код."));
            }
        }
        finally
        {
            if (!completed)
            {
                await flow.ReleaseAsync(pending);
            }
        }
    }
}
