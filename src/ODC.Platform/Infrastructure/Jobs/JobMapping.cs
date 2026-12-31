using System.Globalization;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Shows a job to its owner.
/// </summary>
internal static class JobMapping
{
    /// <summary>
    /// Describes a job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="now">The moment.</param>
    /// <param name="report">Its report, when it has one.</param>
    /// <returns>The job as its owner sees it.</returns>
    public static JobDto ToDto(BackgroundJob job, DateTimeOffset now, ImportOutcome? report = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        var isThere = job.ExpiresAt is { } until && until > now;
        return new JobDto(
            job.Id,
            job.Direction,
            job.Kind,
            job.State,
            job.Format,
            job.Direction == JobDirection.Export ? job.ResultName : NullIfEmpty(job.SourceName),
            job.Direction == JobDirection.Export ? job.ResultSize : job.SourceSize,
            CanDownload: job is { State: JobState.Succeeded, ResultStorageKey: not null } && isThere,
            CanCancel: job is { IsUnfinished: true, IsApplying: false, CancelRequestedAt: null },
            CanConfirm: job is { State: JobState.AwaitingConfirmation, ProblemCount: 0 } && isThere,
            report,
            job.Error,
            job.CreatedAt,
            job.FinishedAt,
            job.ExpiresAt,
            IsNew: job is { SeenAt: null, State: JobState.Succeeded or JobState.Failed or JobState.AwaitingConfirmation });
    }

    /// <summary>
    /// The short code of a prepared file: the audit entries of its making and of its downloads name it, so one leads to the
    /// other.
    /// </summary>
    /// <param name="jobId">The job.</param>
    /// <returns>Eight characters (<c>1A2B-3C4D</c>) of the random part of the identifier.</returns>
    public static string CodeOf(Guid jobId)
    {
        var digits = jobId.ToString("N", CultureInfo.InvariantCulture)[^8..].ToUpperInvariant();
        return $"{digits[..4]}-{digits[4..]}";
    }

    /// <summary>
    /// The name of a file, or <see langword="null"/> for one that was forgotten.
    /// </summary>
    /// <param name="name">The kept name.</param>
    /// <returns>The name.</returns>
    private static string? NullIfEmpty(string? name) => string.IsNullOrEmpty(name) ? null : name;
}
