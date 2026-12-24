using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// What a person chose for one category (master database), a column per channel. A category without a row has its default
/// (<see cref="DeliveryPreferences.DefaultModeOf"/>).
/// </summary>
public sealed class NotificationPreference
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationPreference"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="category">The category.</param>
    /// <param name="email">When it is e-mailed.</param>
    public NotificationPreference(Guid userId, NotificationCategory category, DeliveryMode email)
    {
        UserId = userId;
        Category = category;
        Email = email;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the category.
    /// </summary>
    public NotificationCategory Category { get; private set; }

    /// <summary>
    /// Gets when the category is e-mailed.
    /// </summary>
    public DeliveryMode Email { get; private set; }

    /// <summary>
    /// Changes when the category is e-mailed.
    /// </summary>
    /// <param name="mode">The mode.</param>
    public void SetEmail(DeliveryMode mode) => Email = mode;
}
