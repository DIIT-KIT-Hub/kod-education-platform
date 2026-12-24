namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// How a person wants to be told outside the cabinet, with the defaults in place of what they never chose. A further channel
/// adds its switch and its modes here.
/// </summary>
internal sealed record DeliveryPreferences
{
    /// <summary>
    /// The hour of the digest (Kyiv time) until the person chooses one.
    /// </summary>
    public const int DefaultDigestHour = 9;

    /// <summary>
    /// Gets the preferences of a person who never changed them.
    /// </summary>
    public static DeliveryPreferences Default { get; } = new();

    /// <summary>
    /// Gets a value indicating whether e-mails about notifications are sent at all (the master switch).
    /// </summary>
    public bool EmailEnabled { get; init; } = true;

    /// <summary>
    /// Gets the hour of the digest, 0 to 23 in Kyiv.
    /// </summary>
    public int DigestHour { get; init; } = DefaultDigestHour;

    /// <summary>
    /// Gets what the person chose for the e-mails; a category left out has its default.
    /// </summary>
    public IReadOnlyDictionary<NotificationCategory, DeliveryMode> Email { get; init; } = new Dictionary<NotificationCategory, DeliveryMode>();

    /// <summary>
    /// The mode of a category until the person chooses one: what waits for them comes at once, what only informs them once a
    /// day, conversations not at all.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public static DeliveryMode DefaultModeOf(NotificationCategory category) => category switch
    {
        NotificationCategory.DocumentsAction or NotificationCategory.Requests => DeliveryMode.Immediately,
        NotificationCategory.DocumentsProgress => DeliveryMode.Digest,
        _ => DeliveryMode.Off,
    };

    /// <summary>
    /// The chosen mode of a category for the e-mails, whatever the master switch says.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public DeliveryMode EmailModeOf(NotificationCategory category)
        => Email.TryGetValue(category, out var mode) ? mode : DefaultModeOf(category);

    /// <summary>
    /// What a channel does with a category.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="category">The category.</param>
    /// <returns>The mode; <see cref="DeliveryMode.Off"/> while the channel is switched off.</returns>
    public DeliveryMode ModeOf(NotificationChannel channel, NotificationCategory category)
        => channel == NotificationChannel.Email && EmailEnabled ? EmailModeOf(category) : DeliveryMode.Off;
}
