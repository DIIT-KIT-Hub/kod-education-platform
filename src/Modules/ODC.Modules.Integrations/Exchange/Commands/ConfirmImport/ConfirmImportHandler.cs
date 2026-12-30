using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.ConfirmImport;

/// <summary>
/// Hands the confirmation to the desk.
/// </summary>
/// <param name="desk">The person's jobs.</param>
internal sealed class ConfirmImportHandler(IJobDesk desk) : IRequestHandler<ConfirmImportCommand, Result<JobDto>>
{
    /// <inheritdoc />
    public Task<Result<JobDto>> HandleAsync(ConfirmImportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ConfirmAsync(request.Id, cancellationToken);
    }
}
