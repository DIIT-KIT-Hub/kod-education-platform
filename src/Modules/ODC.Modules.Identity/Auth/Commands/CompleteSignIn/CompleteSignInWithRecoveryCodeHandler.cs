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
/// Signs in with a recovery code (each works once). The pending sign-in is held while the code is checked, like the
/// authenticator's.
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CompleteSignInWithRecoveryCodeHandler(SignInManager<User> signInManager, SignInFlow flow, IAuditLogger audit) : IRequestHandler<CompleteSignInWithRecoveryCodeCommand, Result>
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
        if (pending.User is not { TwoFactorEnabled: true } user)
        {
            await flow.ReleaseAsync(pending);
            return SignInFlow.NoPendingSignIn();
        }

        var completed = false;
        try
        {
            var result = await signInManager.TwoFactorRecoveryCodeSignInAsync((request.Code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal));
            if (result.Succeeded)
            {
                completed = true;
                await flow.RecordSignInAsync(user, "Пароль + резервний код", cancellationToken);
                return Result.Success();
            }

            if (result.IsLockedOut)
            {
                return SignInFlow.LockedOut();
            }

            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний резервний код", cancellationToken);
            return Error.Validation(Texts.T("Резервний код недійсний."));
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
