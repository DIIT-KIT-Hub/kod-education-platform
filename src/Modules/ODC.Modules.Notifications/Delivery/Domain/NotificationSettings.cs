using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// The account's settings of the delivery outside the cabinet (master database: they follow the person to every
/// organization). An account without a row has the defaults (<see cref="DeliveryPreferences"/>).
/// </summary>
public sealed class NotificationSettings
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationSettings"/> class with the defaults.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    public NotificationSettings(Guid userId)
    {
        UserId = userId;
        EmailEnabled = DeliveryPreferences.Default.EmailEnabled;
        DigestHour = DeliveryPreferences.DefaultDigestHour;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets a value indicating whether e-mails about notifications are sent.
    /// </summary>
    public bool EmailEnabled { get; private set; }

    /// <summary>
    /// Gets the hour of the digest, 0 to 23 in Kyiv.
    /// </summary>
    public int DigestHour { get; private set; }

    /// <summary>
    /// Sets the settings.
    /// </summary>
    /// <param name="emailEnabled">Whether e-mails about notifications are sent.</param>
    /// <param name="digestHour">The hour of the digest in Kyiv.</param>
    /// <exception cref="DomainException">The hour is none of a day.</exception>
    public void Set(bool emailEnabled, int digestHour)
    {
        if (digestHour is < 0 or > 23)
        {
            throw new DomainException(Texts.T("Оберіть годину зведення від 0 до 23."));
        }

        EmailEnabled = emailEnabled;
        DigestHour = digestHour;
    }
}
