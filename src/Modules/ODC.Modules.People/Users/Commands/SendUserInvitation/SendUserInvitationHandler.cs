using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.SendUserInvitation;

/// <summary>
/// Sends the invitation to an active account that awaits activation.
/// </summary>
/// <param name="directory">The user administration rules.</param>
internal sealed class SendUserInvitationHandler(UserDirectory directory) : IRequestHandler<SendUserInvitationCommand, Result>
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
            return Error.Validation(Texts.T("Запрошення надсилається лише активним обліковим записам, які ще не активовано."));
        }

        if (!directory.CanSendEmail)
        {
            return new Error("email_unavailable", Texts.T("Надсилання листів не налаштовано."), ErrorType.Unavailable);
        }

        directory.Invite(user.Value);
        return Result.Success();
    }
}
