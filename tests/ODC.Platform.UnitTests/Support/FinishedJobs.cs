using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The events of the jobs that ended, as other modules get them.
/// </summary>
internal sealed class FinishedJobs
{
    /// <summary>
    /// Gets the events in their order.
    /// </summary>
    public List<JobFinished> Events { get; } = [];
}
