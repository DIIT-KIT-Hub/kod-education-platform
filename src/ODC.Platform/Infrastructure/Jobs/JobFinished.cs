using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A job that its owner no longer watches ended (it took longer than <see cref="JobOptions.NoticeAfter"/>). It names no
/// file and no content: whoever is told reads the job.
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="UserId">Its owner.</param>
/// <param name="Direction">Whether a file was made or read.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Outcome">The outcome.</param>
[IntegrationEvent("platform.job-finished")]
public sealed record JobFinished(Guid JobId, Guid UserId, JobDirection Direction, string Kind, JobOutcome Outcome) : IIntegrationEvent;
