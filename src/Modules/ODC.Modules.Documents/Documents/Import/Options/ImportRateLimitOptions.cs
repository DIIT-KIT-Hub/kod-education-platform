using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Import.Options;

/// <summary>
/// How often one person may have signatures made elsewhere checked (section <c>RateLimits</c>).
/// </summary>
public sealed class ImportRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many imports, trial ones too, one person makes an hour.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentImports { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many times an hour one person has imported signatures checked again.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentImportChecks { get; set; } = 30;
}
