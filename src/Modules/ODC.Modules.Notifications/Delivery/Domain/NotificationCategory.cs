namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// What a person decides about: the kinds of notifications grouped by what they ask of the reader
/// (<see cref="NotificationCategories"/> says which kind belongs where). The numbers are part of the unsubscribe links, so
/// they never change.
/// </summary>
public enum NotificationCategory
{
    /// <summary>A document asks the person to do something (to sign it).</summary>
    DocumentsAction = 0,

    /// <summary>Something happened to a document of the person (signed by everybody, refused).</summary>
    DocumentsProgress = 1,

    /// <summary>New messages in the chats.</summary>
    Chats = 2,

    /// <summary>Answers under the news.</summary>
    News = 3,

    /// <summary>Requests to the support.</summary>
    Requests = 4,

    /// <summary>The person's exports and imports made in the background.</summary>
    Exchange = 5,

    /// <summary>What happens in the person's deal rooms.</summary>
    Deals = 6,
}
