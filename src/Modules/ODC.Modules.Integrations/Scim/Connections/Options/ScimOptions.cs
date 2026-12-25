using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.Scim.Connections.Options;

/// <summary>
/// The limits of the provisioning connections (section <c>Integrations:Scim</c>).
/// </summary>
public sealed class ScimOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Integrations:Scim";

    /// <summary>
    /// Gets or sets the longest life of a token, in days: every token ends.
    /// </summary>
    [Range(1, 730)]
    public int LongestLifetimeDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets the life the page offers first, in days.
    /// </summary>
    [Range(1, 730)]
    public int DefaultLifetimeDays { get; set; } = 180;

    /// <summary>
    /// Gets or sets how many connections that are not revoked one organization may have.
    /// </summary>
    [Range(1, 50)]
    public int MaxPerOrganization { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many requests a minute one connection makes (every server enforces its share).
    /// </summary>
    [Range(1, 100_000)]
    public int RequestsPerMinute { get; set; } = 300;

    /// <summary>
    /// Gets or sets how many refused tokens a minute one address may send before it is answered 429 (every server enforces its
    /// share). A right token is never refused for the wrong ones of a neighbour.
    /// </summary>
    [Range(1, 100_000)]
    public int FailuresPerMinute { get; set; } = 30;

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
