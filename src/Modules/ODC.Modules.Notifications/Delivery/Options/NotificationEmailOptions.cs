using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Notifications.Delivery.Options;

/// <summary>
/// The e-mails about notifications (section <c>Notifications:Email</c>). What the limits hold back is not lost: the next digest
/// tells of it. Whether e-mails are sent at all follows from the section <c>Email</c>.
/// </summary>
public sealed class NotificationEmailOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Notifications:Email";

    /// <summary>
    /// Gets or sets how long an immediate e-mail waits: whoever reads the notification in the cabinet meanwhile gets none.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "01:00:00", ParseLimitsInInvariantCulture = true)]
    public TimeSpan Delay { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets or sets how long after an immediate e-mail about an item a person gets no further one about it.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "1.00:00:00", ParseLimitsInInvariantCulture = true)]
    public TimeSpan ItemInterval { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how many immediate e-mails a person gets in an hour at most.
    /// </summary>
    [Range(1, 1000)]
    public int MaxPerHour { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many notifications a digest lists; it only counts the rest.
    /// </summary>
    [Range(1, 200)]
    public int DigestLines { get; set; } = 30;

    /// <summary>
    /// Gets or sets how old an unread notification may be to be listed in a digest, in days.
    /// </summary>
    [Range(1, 365)]
    public int DigestDays { get; set; } = 30;
}
