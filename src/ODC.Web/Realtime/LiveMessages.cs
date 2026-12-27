using Microsoft.AspNetCore.SignalR;
using ODC.Platform.Shared.Realtime;

namespace ODC.Web.Realtime;

/// <summary>
/// Pushes the modules' messages to every open page of users, or of everybody, over <see cref="LiveHub"/> (users identified
/// by the token subject, <see cref="SubjectUserIdProvider"/>).
/// </summary>
/// <param name="hub">The hub context.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LiveMessages(IHubContext<LiveHub> hub, ILogger<LiveMessages> logger) : ILiveMessages
{
    /// <inheritdoc />
    public void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentException.ThrowIfNullOrEmpty(method);
        if (users.Count > 0)
        {
            // A slow or gone page must not delay the request that made the change.
            _ = SendAsync(clients => clients.Users([.. users.Select(static id => id.ToString())]), method, arguments);
        }
    }

    /// <inheritdoc />
    public void SendToEveryone(string method, params object?[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        _ = SendAsync(static clients => clients.All, method, arguments);
    }

    /// <summary>
    /// Logs a message that did not reach the pages.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="method">The client method.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The live message {Method} was not sent to the open pages")]
    private static partial void LogSendFailed(ILogger logger, string method, Exception exception);

    /// <summary>
    /// Sends the message and logs a failure.
    /// </summary>
    /// <param name="recipients">Chooses the pages.</param>
    /// <param name="method">The client method.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>A task.</returns>
    private async Task SendAsync(Func<IHubClients, IClientProxy> recipients, string method, object?[] arguments)
    {
        try
        {
            await recipients(hub.Clients).SendCoreAsync(method, arguments);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogSendFailed(logger, method, exception);
        }
    }
}
