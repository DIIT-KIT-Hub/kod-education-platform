using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;

/// <summary>
/// Saves the password (the account no longer awaits activation).
/// </summary>
/// <param name="activation">The activation engine.</param>
internal sealed class SetActivationPasswordHandler(AccountActivationService activation) : IRequestHandler<SetActivationPasswordCommand, Result<User>>
{
    /// <inheritdoc />
    public Task<Result<User>> HandleAsync(SetActivationPasswordCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return activation.CompleteAsync(request.Flow, request.NewPassword, cancellationToken);
    }
}
