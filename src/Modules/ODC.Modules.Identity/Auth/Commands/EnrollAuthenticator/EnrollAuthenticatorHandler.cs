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
/// Verifies the code (wrong codes count toward the lockout), enables the second factor and signs in.
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="httpContextAccessor">The current request (ends the password step cookie).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class EnrollAuthenticatorHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    SignInFlow flow,
    IAuditLogger audit,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>>
{
    /// <inheritdoc />
    public async Task<Result<RecoveryCodesResponseDto>> HandleAsync(EnrollAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: false } user)
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return SignInFlow.LockedOut();
        }

        // The key of this pending sign-in goes to the account now; it is enabled only after the right code.
        if (!await flow.UseAuthenticatorDraftAsync(user, cancellationToken))
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (!await userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, SignInFlow.NormalizeCode(request.Code)))
        {
            await userManager.AccessFailedAsync(user);
            if (await userManager.IsLockedOutAsync(user))
            {
                await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, "Підключення автентифікатора", cancellationToken);
                return SignInFlow.LockedOut();
            }

            return Error.Validation(Texts.T("Код неправильний. Перевірте час на телефоні та спробуйте наступний код."));
        }

        if (!await signInManager.CanSignInAsync(user))
        {
            return SignInFlow.NoPendingSignIn();
        }

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
        user.RecordSignIn(timeProvider.GetUtcNow());
        await userManager.UpdateAsync(user);

        await httpContextAccessor.HttpContext!.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await signInManager.SignInWithClaimsAsync(user, request.RememberMe, [new Claim(AppClaimTypes.AuthenticationMethod, "mfa")]);

        await audit.WriteAsync(AuditActions.AuthenticatorEnrolled, user.Id, user.FullName, null, cancellationToken);
        await audit.WriteAsync(AuditActions.SignIn, user.Id, user.FullName, "Пароль + новий автентифікатор", cancellationToken);
        return new RecoveryCodesResponseDto([.. codes]);
    }
}
