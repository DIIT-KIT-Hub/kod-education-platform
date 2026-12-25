using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// The log of the service (<c>Logs</c>): JSON lines on the console and, with a path, in a file.
/// </summary>
internal sealed class LogOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Logs";

    /// <summary>
    /// Gets or sets the path of the file; the day is put before its extension. Empty: the console alone.
    /// </summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how many files are kept.
    /// </summary>
    [Range(1, 1000)]
    public int RetainedFiles { get; set; } = 14;

    /// <summary>
    /// Gets or sets how large a file grows before the next one begins.
    /// </summary>
    [Range(1, 1024)]
    public int MaxFileMegabytes { get; set; } = 50;
}
