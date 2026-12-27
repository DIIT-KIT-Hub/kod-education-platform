using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Capture.Options;

/// <summary>
/// The reading of a file for the proposals of its card (section <c>Documents:Capture</c>). It reads the file's own text by
/// rules; no other program and no model takes part.
/// </summary>
public sealed class CaptureOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Capture";

    /// <summary>
    /// Gets or sets a value indicating whether files are read for proposals (on by default).
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets how many files one server reads at once.
    /// </summary>
    [Range(1, 32)]
    public int Concurrency { get; set; } = 2;

    /// <summary>
    /// Gets or sets how many seconds the reading of a file may take.
    /// </summary>
    [Range(1, 60)]
    public int TimeoutSeconds { get; set; } = 10;
}
