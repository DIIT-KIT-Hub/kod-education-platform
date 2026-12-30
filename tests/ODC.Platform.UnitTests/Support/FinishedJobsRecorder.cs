using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// Writes every <see cref="JobFinished"/> down.
/// </summary>
/// <param name="finished">Where it is written.</param>
internal sealed class FinishedJobsRecorder(FinishedJobs finished) : IDomainEventHandler<JobFinished>
{
    /// <inheritdoc/>
    public Task HandleAsync(JobFinished domainEvent, CancellationToken cancellationToken)
    {
        finished.Events.Add(domainEvent);
        return Task.CompletedTask;
    }
}
