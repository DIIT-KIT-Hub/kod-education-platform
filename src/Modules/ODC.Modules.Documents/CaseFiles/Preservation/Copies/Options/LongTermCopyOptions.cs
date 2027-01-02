using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;

/// <summary>
/// The long-term copies of signed documents of closed cases (section <c>Documents:LongTerm:Copies</c>). The address of the
/// time-stamping authority, the digest, the deadline and the days of the renewals are those of the evidence records
/// (<see cref="Preservation.Options.PreservationOptions"/>), whose own work may stay off.
/// </summary>
public sealed class LongTermCopyOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:LongTerm:Copies";

    /// <summary>
    /// Gets or sets a value indicating whether copies are made and renewed.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the formats of the signatures that get a copy, separated by commas.
    /// </summary>
    [Required]
    [MaxLength(100)]
    public string Formats { get; set; } = "PAdES";

    /// <summary>
    /// Gets or sets how often the server looks for work.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how many files of one organization are taken in a round.
    /// </summary>
    [Range(1, 500)]
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many time-stamps one organization may take in 24 hours: a provider may charge for each. A file takes
    /// one for every signature it holds, a PDF one for all.
    /// </summary>
    [Range(1, 100_000)]
    public int StampsPerDay { get; set; } = 500;

    /// <summary>
    /// Gets or sets the largest file extended, in megabytes: it is held in memory while it is worked on.
    /// </summary>
    [Range(1, 200)]
    public int MaxFileMegabytes { get; set; } = 50;

    /// <summary>
    /// Gets the largest file extended, in bytes.
    /// </summary>
    internal long MaxFileSize => MaxFileMegabytes * 1024L * 1024L;
}
