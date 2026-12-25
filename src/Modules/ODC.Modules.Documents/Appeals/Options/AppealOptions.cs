using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Appeals.Options;

/// <summary>
/// The settings of the citizens' appeals (<c>Documents:Appeals</c>). How late in the day and how often the overdue ones are
/// reminded of is set with the deadlines of documents (<c>Documents:Deadlines</c>).
/// </summary>
public sealed class AppealOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Documents:Appeals";

    /// <summary>
    /// Gets or sets how many years after an appeal is closed the personal data of its applicant is kept.
    /// </summary>
    [Range(1, 75)]
    public int RetentionYears { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many days before the deadline the executor and the manager are first reminded.
    /// </summary>
    [Range(1, 30)]
    public int RemindBeforeDays { get; set; } = 3;
}
