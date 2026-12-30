namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The row a job waits in. An organization has one job of a lane under way at a time, and the lanes do not wait for one
/// another: a small file is ready in seconds while a register of a million rows is being made.
/// </summary>
public enum JobLane
{
    /// <summary>
    /// The exports; one that turns out to be long goes over to <see cref="LargeExports"/>.
    /// </summary>
    Exports,

    /// <summary>
    /// The imports.
    /// </summary>
    Imports,

    /// <summary>
    /// The exports too long for the quick lane (<see cref="Reporting.ReportLimits"/>).
    /// </summary>
    LargeExports,
}
