using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Capture.Options;

/// <summary>
/// The recognition of a scan a person asks for while filling in a card (section <c>Documents:Capture:Scans</c>). The
/// processing service does it (<c>Processing:Url</c>), never this process.
/// </summary>
public sealed class CaptureScanOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Capture:Scans";

    /// <summary>
    /// Gets or sets a value indicating whether a scan may be recognized for proposals (off by default).
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets how many seconds the person waits for the recognition, with the waiting for its turn there.
    /// </summary>
    [Range(5, 300)]
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many of the first pages are recognized; never more than the service's own limit.
    /// </summary>
    [Range(1, 50)]
    public int MaxPages { get; set; } = 3;
}
