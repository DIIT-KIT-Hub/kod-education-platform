namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The states of a job.
/// </summary>
public enum JobState
{
    /// <summary>
    /// Waits for a worker.
    /// </summary>
    Queued,

    /// <summary>
    /// A worker holds it (its lease is in force).
    /// </summary>
    Running,

    /// <summary>
    /// A file was checked, nothing is changed yet: the person looks at the report and confirms the import or gives it up.
    /// </summary>
    AwaitingConfirmation,

    /// <summary>
    /// Done: the file is ready, or the import is saved.
    /// </summary>
    Succeeded,

    /// <summary>
    /// Refused or failed for good; nothing was changed.
    /// </summary>
    Failed,

    /// <summary>
    /// Given up by its owner before anything was changed.
    /// </summary>
    Cancelled,

    /// <summary>
    /// Its files were deleted after their time.
    /// </summary>
    Expired,
}
