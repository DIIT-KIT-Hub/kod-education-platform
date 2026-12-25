using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Import.Options;

/// <summary>
/// How documents signed elsewhere are brought in (section <c>Documents:Import</c>).
/// </summary>
public sealed class ImportOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Import";

    /// <summary>
    /// Gets or sets how many files one person imports a day.
    /// </summary>
    [Range(1, 100_000)]
    public int FilesPerDay { get; set; } = 500;

    /// <summary>
    /// Gets or sets the largest request in megabytes: every file of one import together.
    /// </summary>
    [Range(45, 1000)]
    public int MaxRequestMegabytes { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many files the server inspects at once.
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentChecks { get; set; } = 2;

    /// <summary>
    /// Gets or sets how long a file waits for its turn, in seconds.
    /// </summary>
    [Range(1, 120)]
    public int CheckWaitSeconds { get; set; } = 15;
}
