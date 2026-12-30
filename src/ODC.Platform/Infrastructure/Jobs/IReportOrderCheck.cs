using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What is asked before an export is ordered, so the person learns at once that there is nothing to make: the journal they
/// name does not exist here or is out of their reach. The export asks everything again as it is made. An export that names no
/// object needs none.
/// </summary>
/// <typeparam name="TQuery">The query of the export.</typeparam>
public interface IReportOrderCheck<in TQuery>
    where TQuery : IQuery<Result<DownloadableFile>>
{
    /// <summary>
    /// Refuses an order that would come to nothing.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    Task<Error?> CheckAsync(TQuery query, CancellationToken cancellationToken);
}
