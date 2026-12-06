using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;

/// <summary>
/// Reads the state.
/// </summary>
/// <param name="activation">The activation engine.</param>
internal sealed class GetActivationStatusHandler(AccountActivationService activation) : IRequestHandler<GetActivationStatusQuery, ActivationStatus>
{
    /// <inheritdoc />
    public Task<ActivationStatus> HandleAsync(GetActivationStatusQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return activation.GetStatusAsync(request.Flow, cancellationToken);
    }
}
