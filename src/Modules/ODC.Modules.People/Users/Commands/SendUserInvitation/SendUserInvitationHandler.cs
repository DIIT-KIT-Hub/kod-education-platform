using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.SendUserInvitation;

/// <summary>
/// Sends the invitation to an active account that awaits activation. A new invitation lets the account have codes again
/// at once: the wrong codes of earlier ones (anyone's) no longer count.
/// </summary>
/// <param name="directory">The user administration rules.</param>
/// <param name="identity">Saves the account.</param>
internal sealed class SendUserInvitationHandler(UserDirectory directory, IIdentityService identity) : IRequestHandler<SendUserInvitationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SendUserInvitationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        if (!user.Value.IsActive || !user.Value.AwaitsActivation)
        {
            return Error.Validation(Texts.T("Запрошення можна надіслати лише незаблокованому обліковому запису, який ще не активовано."));
        }

        if (!directory.CanSendEmail)
        {
            return new Error(EmailOptions.UnavailableCode, Texts.T("Надсилання листів не налаштовано."), ErrorType.Unavailable);
        }

        if (user.Value.ActivationFailures > 0)
        {
            user.Value.ResetActivationFailures();
            if (await identity.UpdateAsync(user.Value) is { IsSuccess: false } failed)
            {
                return failed;
            }
        }

        await directory.InviteAsync([user.Value], cancellationToken);
        return Result.Success();
    }
}
