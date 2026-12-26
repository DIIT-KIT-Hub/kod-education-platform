namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// What became of a change of an account's preferences (<see cref="DeliveryPreferenceStore.ChangeAsync"/>).
/// </summary>
internal enum PreferenceChange
{
    /// <summary>
    /// The preferences were so already: nothing was written.
    /// </summary>
    Nothing,

    /// <summary>
    /// The new preferences are saved.
    /// </summary>
    Saved,

    /// <summary>
    /// The preferences changed since they were shown: nothing was written.
    /// </summary>
    Outdated,
}
