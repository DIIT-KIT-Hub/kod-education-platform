using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.RemoveJob;

/// <summary>
/// Hands the request to the desk.
/// </summary>
/// <param name="desk">The person's jobs.</param>
internal sealed class RemoveJobHandler(IJobDesk desk) : IRequestHandler<RemoveJobCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(RemoveJobCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.RemoveAsync(request.Id, cancellationToken);
    }
}
