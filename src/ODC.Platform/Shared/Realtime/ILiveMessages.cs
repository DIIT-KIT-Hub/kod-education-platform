namespace ODC.Platform.Shared.Realtime;

/// <summary>
/// Pushes messages to every open page of users (the host carries them over its SignalR hub, to the connections of the
/// token subject; with several servers a SignalR backplane carries them to all of them). The modules name the client
/// method and its arguments, serialized with the API conventions. Sending never waits for the pages and never fails the
/// change that caused it: a failure is logged.
/// </summary>
public interface ILiveMessages
{
    /// <summary>
    /// Sends a message to the open pages of users; nothing when there are none.
    /// </summary>
    /// <param name="users">The users.</param>
    /// <param name="method">The client method (e.g. <c>ChatMessageAdded</c>).</param>
    /// <param name="arguments">Its arguments.</param>
    void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments);

    /// <summary>
    /// Sends a message to every open page, whoever is signed in there; so it carries nothing about anybody.
    /// </summary>
    /// <param name="method">The client method (e.g. <c>MaintenanceChanged</c>).</param>
    /// <param name="arguments">Its arguments.</param>
    void SendToEveryone(string method, params object?[] arguments);
}
