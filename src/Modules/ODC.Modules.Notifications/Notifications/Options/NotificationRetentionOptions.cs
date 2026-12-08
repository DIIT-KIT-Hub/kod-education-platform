using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Notifications.Notifications.Options;

/// <summary>
/// How long notifications are kept (section <c>Notifications:Retention</c>): a read one for <see cref="ReadDays"/>
/// after it was read, an unread one for <see cref="UnreadDays"/> after its last event. A notification only points at
/// what happened (the document, the chat, the request keep their own history), so nothing is lost with it; 0 keeps
/// them for ever.
/// </summary>
public sealed class NotificationRetentionOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Notifications:Retention";

    /// <summary>
    /// Gets or sets how many days a read notification is kept after it was read (0: for ever).
    /// </summary>
    [Range(0, 36500)]
    public int ReadDays { get; set; } = 180;

    /// <summary>
    /// Gets or sets how many days an unread notification is kept after its last event (0: for ever; never shorter
    /// than <see cref="ReadDays"/>).
    /// </summary>
    [Range(0, 36500)]
    public int UnreadDays { get; set; } = 365;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UnreadDays != 0 && (ReadDays == 0 || UnreadDays < ReadDays))
        {
            yield return new ValidationResult(
                "An unread notification is kept at least as long as a read one (UnreadDays ≥ ReadDays, 0 keeps them for ever).",
                [nameof(UnreadDays)]);
        }
    }
}
