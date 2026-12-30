namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Which way the data of a job goes.
/// </summary>
public enum JobDirection
{
    /// <summary>
    /// The cabinet makes a file (the report service).
    /// </summary>
    Export,

    /// <summary>
    /// A file is read into the cabinet (the loading service).
    /// </summary>
    Import,
}
