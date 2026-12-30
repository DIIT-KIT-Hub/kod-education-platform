namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// How a job ended, as the other modules are told of it.
/// </summary>
public enum JobOutcome
{
    /// <summary>
    /// The export is ready, or the import was saved.
    /// </summary>
    Succeeded,

    /// <summary>
    /// The file of an import was checked and its owner decides.
    /// </summary>
    AwaitingConfirmation,

    /// <summary>
    /// It failed.
    /// </summary>
    Failed,
}
