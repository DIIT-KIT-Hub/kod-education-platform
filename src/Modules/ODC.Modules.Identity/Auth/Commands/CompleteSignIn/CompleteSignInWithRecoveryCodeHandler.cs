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
/// Signs in with a recovery code (each works once).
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
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: true } user)
        {
            return SignInFlow.NoPendingSignIn();
        }

        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync((request.Code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal));
        if (result.Succeeded)
        {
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
}
