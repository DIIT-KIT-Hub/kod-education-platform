using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Substitution.Options;

/// <summary>
/// The background work of the substitution and of the steps addressed to positions and groups (section
/// <c>Documents:Substitution</c>).
/// </summary>
public sealed class SubstitutionOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Substitution";

    /// <summary>
    /// Gets or sets how often the server tells the substitutes of absences that began, and looks for people for the steps
    /// nobody could act on.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "06:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(5);
}
