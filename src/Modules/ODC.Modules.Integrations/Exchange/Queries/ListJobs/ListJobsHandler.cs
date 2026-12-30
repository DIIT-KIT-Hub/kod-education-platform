using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.ListJobs;

/// <summary>
/// Lists the person's jobs.
/// </summary>
/// <param name="desk">The person's jobs.</param>
internal sealed class ListJobsHandler(IJobDesk desk) : IRequestHandler<ListJobsQuery, Result<PagedResult<JobDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<JobDto>>> HandleAsync(ListJobsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ListAsync(request.Direction, new PageRequest { Page = request.Page, PageSize = request.PageSize }, cancellationToken);
    }
}
