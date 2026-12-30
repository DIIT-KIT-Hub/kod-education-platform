using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.DownloadJobFile;

/// <summary>
/// Opens the file while its owner has the rights it was made with.
/// </summary>
/// <param name="desk">The person's jobs.</param>
internal sealed class DownloadJobFileHandler(IJobDesk desk) : IRequestHandler<DownloadJobFileQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public Task<Result<DownloadableFile>> HandleAsync(DownloadJobFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.OpenFileAsync(request.Id, cancellationToken);
    }
}
