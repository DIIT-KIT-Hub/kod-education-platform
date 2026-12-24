using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUp;

/// <summary>
/// Confirms the sign-in with a code of the authenticator (single use, counted toward the lockout of the second factor
/// before it is checked, like every confirmation code): what needs a fresh confirmation is open to it for
/// <see cref="RefreshTokenStore.ConfirmationLifetime"/>.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="signIns">The sign-ins.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ConfirmStepUpHandler(
    ProfileAccount account,
    IIdentityService identity,
    RefreshTokenStore signIns,
    TimeProvider timeProvider,
    IAuditLogger audit) : IRequestHandler<ConfirmStepUpCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmStepUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (!user.TwoFactorEnabled)
        {
            return Error.Validation(Texts.T("Спершу підключіть застосунок-автентифікатор."));
        }

        if (!await identity.VerifyAuthenticatorCodeAsync(user, request.AuthenticatorCode))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (важлива дія)", cancellationToken);
            return StepUpRefusal.Of(user, timeProvider.GetUtcNow());
        }

        // Not the request's token: the code is used up, so the confirmation is recorded and audited (review R1-C01).
        if (!await signIns.ConfirmAsync(request.SignInId, user.Id, CancellationToken.None))
        {
            return Error.Unauthorized();
        }

        await audit.WriteAsync(AuditActions.StepUpConfirmed, user.Id, user.FullName, "Код автентифікатора", cancellationToken);
        return Result.Success();
    }
}
