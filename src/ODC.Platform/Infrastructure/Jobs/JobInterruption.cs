namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Why an attempt of a job was broken off.
/// </summary>
internal enum JobInterruption
{
    /// <summary>
    /// It was not.
    /// </summary>
    None,

    /// <summary>
    /// The worker stops, or a maintenance began: the job is given back.
    /// </summary>
    Released,

    /// <summary>
    /// It lasted longer than <see cref="JobOptions.MaxDuration"/>.
    /// </summary>
    TimedOut,

    /// <summary>
    /// Its owner gave the job up.
    /// </summary>
    CancelRequested,

    /// <summary>
    /// The job is not this worker's any more.
    /// </summary>
    Lost,
}
