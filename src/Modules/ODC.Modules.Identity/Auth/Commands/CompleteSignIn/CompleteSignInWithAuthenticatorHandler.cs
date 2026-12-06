using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// Signs in with the authenticator code.
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CompleteSignInWithAuthenticatorHandler(SignInManager<User> signInManager, SignInFlow flow, IAuditLogger audit) : IRequestHandler<CompleteSignInWithAuthenticatorCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CompleteSignInWithAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: true } user)
        {
            return SignInFlow.NoPendingSignIn();
        }

        var result = await signInManager.TwoFactorAuthenticatorSignInAsync(SignInFlow.NormalizeCode(request.Code), request.RememberMe, rememberClient: false);
        if (result.Succeeded)
        {
            await flow.RecordSignInAsync(user, "Пароль + автентифікатор", cancellationToken);
            return Result.Success();
        }

        if (result.IsLockedOut)
        {
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, null, cancellationToken);
            return SignInFlow.LockedOut();
        }

        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код автентифікатора", cancellationToken);
        return Error.Validation(Texts.T("Код неправильний або вже недійсний. Спробуйте наступний код."));
    }
}
