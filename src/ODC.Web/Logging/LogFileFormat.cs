namespace ODC.Web.Logging;

/// <summary>
/// The form of the daily log files.
/// </summary>
public enum LogFileFormat
{
    /// <summary>
    /// Lines to read: the time, the level, the source, the trace identifier and the message.
    /// </summary>
    Text,

    /// <summary>
    /// One compact JSON object (CLEF) per event, with its text and its template, every property and the
    /// trace and span identifiers.
    /// </summary>
    Json,
}
