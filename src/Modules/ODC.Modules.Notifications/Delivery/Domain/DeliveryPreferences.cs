namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// How a person wants to be told outside the cabinet, with the defaults in place of what they never chose. A further channel
/// adds its switch and its modes here: that of the push and of Telegram is whether the person connected them.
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
    /// Gets the number of the last change (<see cref="NotificationSettings.Revision"/>).
    /// </summary>
    public int Revision { get; init; }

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
    /// Gets a value indicating whether the person turned the notifications on in a browser.
    /// </summary>
    public bool PushConnected { get; init; }

    /// <summary>
    /// Gets a value indicating whether the person linked a Telegram chat.
    /// </summary>
    public bool TelegramConnected { get; init; }

    /// <summary>
    /// Gets what the person chose for the browsers; a category left out has its default.
    /// </summary>
    public IReadOnlyDictionary<NotificationCategory, DeliveryMode> Push { get; init; } = new Dictionary<NotificationCategory, DeliveryMode>();

    /// <summary>
    /// Gets what the person chose for Telegram; a category left out has its default.
    /// </summary>
    public IReadOnlyDictionary<NotificationCategory, DeliveryMode> Telegram { get; init; } = new Dictionary<NotificationCategory, DeliveryMode>();

    /// <summary>
    /// The mode of a category until the person chooses one: what waits for them comes at once, what only informs them once a
    /// day, conversations not at all.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public static DeliveryMode DefaultModeOf(NotificationCategory category) => category switch
    {
        NotificationCategory.DocumentsAction or NotificationCategory.Requests or NotificationCategory.Exchange => DeliveryMode.Immediately,
        NotificationCategory.DocumentsProgress => DeliveryMode.Digest,
        _ => DeliveryMode.Off,
    };

    /// <summary>
    /// The mode of a category for a connected channel other than e-mail until the person chooses one: what asks something of
    /// them comes at once, the rest never (such a channel has no digest).
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public static DeliveryMode DefaultMessageModeOf(NotificationCategory category)
        => category is NotificationCategory.DocumentsAction or NotificationCategory.Requests or NotificationCategory.Exchange ? DeliveryMode.Immediately : DeliveryMode.Off;

    /// <summary>
    /// The chosen mode of a category for the e-mails, whatever the master switch says.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public DeliveryMode EmailModeOf(NotificationCategory category)
        => Email.TryGetValue(category, out var mode) ? mode : DefaultModeOf(category);

    /// <summary>
    /// The chosen mode of a category for the browsers, connected or not.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public DeliveryMode PushModeOf(NotificationCategory category)
        => Push.TryGetValue(category, out var mode) ? mode : DefaultMessageModeOf(category);

    /// <summary>
    /// The chosen mode of a category for Telegram, connected or not.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The mode.</returns>
    public DeliveryMode TelegramModeOf(NotificationCategory category)
        => Telegram.TryGetValue(category, out var mode) ? mode : DefaultMessageModeOf(category);

    /// <summary>
    /// What a channel does with a category.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="category">The category.</param>
    /// <returns>The mode; <see cref="DeliveryMode.Off"/> while the channel is switched off or not connected.</returns>
    public DeliveryMode ModeOf(NotificationChannel channel, NotificationCategory category) => channel switch
    {
        NotificationChannel.Email when EmailEnabled => EmailModeOf(category),
        NotificationChannel.Push when PushConnected => PushModeOf(category),
        NotificationChannel.Telegram when TelegramConnected => TelegramModeOf(category),
        _ => DeliveryMode.Off,
    };
}
