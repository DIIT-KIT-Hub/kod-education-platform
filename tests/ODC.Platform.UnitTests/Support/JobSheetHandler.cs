using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// Prepares the file of <see cref="JobSheetQuery"/> as the test's <see cref="JobScript"/> says.
/// </summary>
/// <param name="script">What the test told the jobs to do.</param>
/// <param name="services">The services of the unit of work.</param>
internal sealed class JobSheetHandler(JobScript script, IServiceProvider services) : IRequestHandler<JobSheetQuery, Result<DownloadableFile>>
{
    /// <inheritdoc/>
    public Task<Result<DownloadableFile>> HandleAsync(JobSheetQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        script.Exports.Add(request.Search);
        return script.Export(services, cancellationToken);
    }
}
