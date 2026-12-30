namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// What a mark beside a record of a sheet says. A mark is an icon that stands before its word, never instead of it.
/// </summary>
public enum ReportTone
{
    /// <summary>
    /// Nothing special (a dot).
    /// </summary>
    Neutral,

    /// <summary>
    /// Done: signed, approved, acknowledged (a check mark).
    /// </summary>
    Done,

    /// <summary>
    /// Waited for (a clock).
    /// </summary>
    Waiting,

    /// <summary>
    /// Refused, annulled or failed (a cross).
    /// </summary>
    Refused,

    /// <summary>
    /// Worth attention (a triangle).
    /// </summary>
    Warning,
}
