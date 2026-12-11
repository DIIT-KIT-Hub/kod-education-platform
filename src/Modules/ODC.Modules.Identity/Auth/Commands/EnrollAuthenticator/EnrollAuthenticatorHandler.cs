using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// Verifies the code (wrong codes count toward the lockout), enables the second factor and signs in. The pending sign-in
/// is held while the code is checked and redeemed before the authenticator is enabled, so it completes once (review I1).
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="httpContextAccessor">The current request (ends the password step cookie).</param>
internal sealed class EnrollAuthenticatorHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    SignInFlow flow,
    IAuditLogger audit,
    IHttpContextAccessor httpContextAccessor) : IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>>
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
            var result = await EnrollAsync(held.Value.User, request, cancellationToken);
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
    /// <param name="pendingUser">The user who passed the password step.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recovery codes, or an error.</returns>
    private async Task<Result<RecoveryCodesResponseDto>> EnrollAsync(User pendingUser, EnrollAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        if (pendingUser is not { TwoFactorEnabled: false } user || !await signInManager.CanSignInAsync(user))
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return SignInFlow.LockedOut();
        }

        // The key of this pending sign-in goes to the account now; it is enabled only after the right code. (A save that
        // races a parallel attempt fails on the concurrency stamp the attempt changed: it never writes a count back.)
        if (!await flow.UseAuthenticatorDraftAsync(user, cancellationToken))
        {
            return SignInFlow.NoPendingSignIn();
        }

        // Counted on the account before the code is checked, like every second factor (review R1-Q01).
        var code = SignInFlow.NormalizeCode(request.Code);
        var outcome = await flow.CheckAsync(user, () => userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, code), cancellationToken);
        if (outcome == SecondFactorOutcome.LockedOut)
        {
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, SignInFlow.LockDetails(user, "Підключення автентифікатора"), cancellationToken);
            return SignInFlow.LockedOut();
        }

        if (outcome == SecondFactorOutcome.Wrong)
        {
            return Error.Validation(Texts.T("Код неправильний. Перевірте час на телефоні та спробуйте наступний код."));
        }

        // The pending sign-in ends first: its token is redeemed, and a request that lost the race to another one
        // fails here, before the authenticator is enabled or a session issued.
        await httpContextAccessor.HttpContext!.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
        await signInManager.SignInWithClaimsAsync(user, request.RememberMe, [new Claim(AppClaimTypes.AuthenticationMethod, "mfa")]);

        await audit.WriteAsync(AuditActions.AuthenticatorEnrolled, user.Id, user.FullName, null, cancellationToken);
        await flow.RecordSignInAsync(user, "Пароль + новий автентифікатор", cancellationToken);
        return new RecoveryCodesResponseDto([.. codes]);
    }
}
