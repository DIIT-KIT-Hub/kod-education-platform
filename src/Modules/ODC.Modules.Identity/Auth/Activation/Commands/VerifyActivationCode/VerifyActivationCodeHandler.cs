using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;

/// <summary>
/// Verifies the code.
/// </summary>
/// <param name="activation">The activation engine.</param>
internal sealed class VerifyActivationCodeHandler(AccountActivationService activation) : IRequestHandler<VerifyActivationCodeCommand, Result<ActivatedAccount>>
{
    /// <inheritdoc />
    public Task<Result<ActivatedAccount>> HandleAsync(VerifyActivationCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return activation.VerifyAsync(request.Flow, request.Code, cancellationToken);
    }
}
