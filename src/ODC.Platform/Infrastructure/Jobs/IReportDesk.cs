using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Answers the request of an export: with the file while it is small, with a job when it is too large to be waited for and
/// the caller allows that (<c>Prefer: respond-async</c>, RFC 7240).
/// </summary>
public interface IReportDesk
{
    /// <summary>
    /// Sends the query of an export and answers with its file. When the export refuses with
    /// <see cref="Reporting.ReportLimits.TooLargeCode"/> and the request allows it, the very same query is kept and sent
    /// again by a worker, as the same person, with the larger limit: the answer is then 202 with the job.
    /// </summary>
    /// <typeparam name="TQuery">The query, registered with <c>AddReportJob&lt;TQuery&gt;(kind)</c>.</typeparam>
    /// <param name="query">The query.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the file, 202 with the job, or the refusal.</returns>
    Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> AnswerAsync<TQuery>(TQuery query, HttpContext context, CancellationToken cancellationToken)
        where TQuery : IQuery<Result<DownloadableFile>>;
}
