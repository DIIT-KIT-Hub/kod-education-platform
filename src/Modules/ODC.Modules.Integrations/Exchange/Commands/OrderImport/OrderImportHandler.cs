using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.OrderImport;

/// <summary>
/// Hands the file to the desk.
/// </summary>
/// <param name="desk">Takes the files.</param>
internal sealed class OrderImportHandler(IImportDesk desk) : IRequestHandler<OrderImportCommand, Result<JobDto>>
{
    /// <inheritdoc />
    public Task<Result<JobDto>> HandleAsync(OrderImportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.OrderAsync(request.Kind, request.File, request.Options, request.RequestKey, cancellationToken);
    }
}
