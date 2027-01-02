using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Search.Options;

/// <summary>
/// The recognition of the words of scans, so that they are found too (section <c>Documents:Search:Recognition</c>). The
/// processing service does it (<c>Processing:Url</c>), never this process.
/// </summary>
public sealed class RecognitionOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Search:Recognition";

    /// <summary>
    /// Gets or sets a value indicating whether scans are read (off by default). Those saved before are read too.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets how many scans one process has read at once. The service reads one at a time and lets two wait.
    /// </summary>
    [Range(1, 8)]
    public int Concurrency { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many seconds one scan may take, with the waiting for its turn there: more than the service's own
    /// time for a scan (<c>Recognition:TimeoutSeconds</c>, 120).
    /// </summary>
    [Range(30, 900)]
    public int TimeoutSeconds { get; set; } = 180;

    /// <summary>
    /// Gets or sets how many scans of one organization are read within 24 hours; the others wait. A mass import of one
    /// organization then never keeps the service from the others for days.
    /// </summary>
    [Range(1, 100_000)]
    public int FilesPerDay { get; set; } = 200;

    /// <summary>
    /// Gets or sets how many pages of one scan are read at most. The service reads a part in one request (its own limits
    /// of pages and time), and the worker asks for the next part until the scan ends, this many pages are read or the text
    /// is as long as the search keeps of a file.
    /// </summary>
    [Range(1, 5000)]
    public int MaxPages { get; set; } = 300;
}
