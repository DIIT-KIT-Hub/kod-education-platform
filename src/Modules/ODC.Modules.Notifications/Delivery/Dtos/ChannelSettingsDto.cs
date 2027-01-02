namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// What a channel other than e-mail tells the person of: at once or not at all, since only the e-mails have a digest.
/// </summary>
/// <param name="Available">Whether the server can use the channel.</param>
/// <param name="Connected">Whether the person connected it (a browser, a chat); until then it tells nothing.</param>
/// <param name="DocumentsAction">Documents that wait for the person.</param>
/// <param name="DocumentsProgress">What happens to the person's documents.</param>
/// <param name="Chats">New messages.</param>
/// <param name="News">Answers under the news.</param>
/// <param name="Requests">Requests to the support.</param>
/// <param name="Exchange">The person's exports and imports made in the background.</param>
/// <param name="Deals">What happens in the person's deal rooms.</param>
public sealed record ChannelSettingsDto(
    bool Available,
    bool Connected,
    bool DocumentsAction,
    bool DocumentsProgress,
    bool Chats,
    bool News,
    bool Requests,
    bool Exchange,
    bool Deals);
