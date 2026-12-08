using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;

/// <summary>
/// Starts the activation.
/// </summary>
/// <param name="activation">The activation engine.</param>
internal sealed class StartActivationHandler(AccountActivationService activation) : IRequestHandler<StartActivationCommand, Result<ActivationStart>>
{
    /// <inheritdoc />
    public Task<Result<ActivationStart>> HandleAsync(StartActivationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return activation.StartAsync(request.Email, request.Current, cancellationToken);
    }
}
