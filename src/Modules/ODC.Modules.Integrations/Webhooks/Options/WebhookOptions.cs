using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.Webhooks.Options;

/// <summary>
/// The limits of the webhooks (section <c>Integrations:Webhooks</c>).
/// </summary>
public sealed class WebhookOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Integrations:Webhooks";

    /// <summary>
    /// The ports used when the settings name none.
    /// </summary>
    private static readonly int[] DefaultPorts = [443, 8443];

    /// <summary>
    /// Gets or sets how many webhooks one organization may have.
    /// </summary>
    [Range(1, 100)]
    public int MaxPerOrganization { get; set; } = 10;

    /// <summary>
    /// Gets the ports a webhook's address may use (none: 443 and 8443).
    /// </summary>
    public IList<int> AllowedPorts { get; } = [];

    /// <summary>
    /// Gets or sets how many failed attempts in a row switch a webhook off.
    /// </summary>
    [Range(1, 10_000)]
    public int DisableAfterFailures { get; set; } = 50;

    /// <summary>
    /// Gets or sets how many days a delivered event stays in the log.
    /// </summary>
    [Range(1, 365)]
    public int DeliveredRetentionDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets how many days an undelivered event stays in the log.
    /// </summary>
    [Range(1, 365)]
    public int DeadRetentionDays { get; set; } = 30;

    /// <summary>
    /// Lists the ports a webhook's address may use.
    /// </summary>
    /// <returns>The ports.</returns>
    public IReadOnlyCollection<int> ListPorts() => AllowedPorts.Count > 0 ? [.. AllowedPorts] : DefaultPorts;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AllowedPorts.Any(static p => p is < 1 or > 65535))
        {
            yield return new ValidationResult("A port lies between 1 and 65535 (AllowedPorts).", [nameof(AllowedPorts)]);
        }
    }
}
