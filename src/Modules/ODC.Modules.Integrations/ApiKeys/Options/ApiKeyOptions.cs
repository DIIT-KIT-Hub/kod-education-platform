using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.ApiKeys.Options;

/// <summary>
/// The limits of the personal API keys (section <c>Integrations:ApiKeys</c>).
/// </summary>
public sealed class ApiKeyOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Integrations:ApiKeys";

    /// <summary>
    /// Gets or sets the longest life of a key, in days: every key ends.
    /// </summary>
    [Range(1, 730)]
    public int LongestLifetimeDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets the life the page offers first, in days.
    /// </summary>
    [Range(1, 730)]
    public int DefaultLifetimeDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets how many keys in force one person may have, in all their organizations together.
    /// </summary>
    [Range(1, 100)]
    public int MaxPerPerson { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many requests a minute one key makes (every server enforces its share).
    /// </summary>
    [Range(1, 100_000)]
    public int RequestsPerMinute { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many refused keys a minute one address may send before it is answered 429 (every server enforces its
    /// share). A right key is never refused for the wrong ones of a neighbour.
    /// </summary>
    [Range(1, 100_000)]
    public int FailuresPerMinute { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many days an ended key stays in the lists before its row goes away (the audit trail stays).
    /// </summary>
    [Range(1, 3650)]
    public int RetentionDays { get; set; } = 90;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DefaultLifetimeDays > LongestLifetimeDays)
        {
            yield return new ValidationResult(
                "The life offered first is not longer than the longest one (DefaultLifetimeDays ≤ LongestLifetimeDays).",
                [nameof(DefaultLifetimeDays)]);
        }
    }
}
