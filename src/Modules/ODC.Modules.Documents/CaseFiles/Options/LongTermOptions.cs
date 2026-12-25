using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Options;

/// <summary>
/// The regular checks of the stored files of filed documents (section <c>Documents:LongTerm</c>).
/// </summary>
public sealed class LongTermOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:LongTerm";

    /// <summary>
    /// Gets or sets a value indicating whether the files are checked.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets how many days pass between two checks of one document.
    /// </summary>
    [Range(1, 366)]
    public int IntervalDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets how often the server looks for documents to check.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how many documents of one organization are checked at a time.
    /// </summary>
    [Range(1, 1_000)]
    public int BatchSize { get; set; } = 50;
}
