using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Orders an export. Every file of a list, of any size, is made by the background service and kept on the person's page
/// «Файли та імпорт»: no request makes one while the person waits, and no answer holds one.
/// </summary>
public interface IReportDesk
{
    /// <summary>
    /// Keeps the query of an export; a worker sends the very same query as the same person.
    /// </summary>
    /// <typeparam name="TQuery">The query, registered with <c>AddReportJob&lt;TQuery&gt;(kind)</c>.</typeparam>
    /// <param name="query">The query.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job, or the refusal.</returns>
    Task<Results<Accepted<JobDto>, ProblemHttpResult>> OrderAsync<TQuery>(TQuery query, HttpContext context, CancellationToken cancellationToken)
        where TQuery : IQuery<Result<DownloadableFile>>;
}
