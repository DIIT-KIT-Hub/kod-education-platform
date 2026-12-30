namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What a worker learns as it renews the lease of the job it runs.
/// </summary>
internal enum JobLease
{
    /// <summary>
    /// The job is still this worker's.
    /// </summary>
    Held,

    /// <summary>
    /// Its owner gave the job up.
    /// </summary>
    CancelRequested,

    /// <summary>
    /// The job is another worker's, or ended without this one: whatever this one makes is thrown away.
    /// </summary>
    Lost,
}
