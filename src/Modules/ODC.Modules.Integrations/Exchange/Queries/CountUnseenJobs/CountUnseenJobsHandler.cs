using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;

/// <summary>
/// Handles <see cref="CountUnseenJobsQuery"/>.
/// </summary>
/// <param name="desk">The person's jobs.</param>
internal sealed class CountUnseenJobsHandler(IJobDesk desk) : IRequestHandler<CountUnseenJobsQuery, Result<UnseenJobsDto>>
{
    /// <inheritdoc />
    public async Task<Result<UnseenJobsDto>> HandleAsync(CountUnseenJobsQuery request, CancellationToken cancellationToken)
        => new UnseenJobsDto(
            await desk.CountUnseenAsync(JobDirection.Export, cancellationToken),
            await desk.CountUnseenAsync(JobDirection.Import, cancellationToken));
}
