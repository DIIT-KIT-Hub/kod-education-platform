namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// How many rows an export of this unit of work may take (scoped): a request that waits for its file fewer, a job in the
/// background more. A handler reads one row more than <see cref="MaxRows"/> and refuses with <see cref="TooLargeCode"/>.
/// </summary>
public sealed class ReportLimits
{
    /// <summary>
    /// The error code of an export of more rows than a file takes. A request that allows it is then made as a job.
    /// </summary>
    public const string TooLargeCode = "export_too_large";

    /// <summary>
    /// The most rows of a file made while the person waits.
    /// </summary>
    public const int InstantRows = 10_000;

    /// <summary>
    /// The most rows of a file made in the background.
    /// </summary>
    public const int BackgroundRows = 50_000;

    /// <summary>
    /// Gets the most rows.
    /// </summary>
    public int MaxRows { get; private set; } = InstantRows;

    /// <summary>
    /// Lets this unit of work take as many rows as a job may.
    /// </summary>
    public void UseBackground() => MaxRows = BackgroundRows;
}
