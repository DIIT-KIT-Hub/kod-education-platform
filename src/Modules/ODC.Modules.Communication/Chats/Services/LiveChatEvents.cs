using ODC.Modules.Communication.Chats.Dtos;
using ODC.Platform.Shared.Realtime;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// Pushes chat changes to every open page of the members through the platform's live messages. The method names are
/// what the client listens to (<c>shared/realtime/live.ts</c>).
/// </summary>
/// <param name="live">The live messages.</param>
internal sealed class LiveChatEvents(ILiveMessages live) : IChatEvents
{
    /// <inheritdoc />
    public void MessageAdded(IReadOnlyCollection<Guid> recipients, ChatMessageDto message)
    {
        ArgumentNullException.ThrowIfNull(message);
        live.Send(recipients, "ChatMessageAdded", message);
    }

    /// <inheritdoc />
    public void MessageChanged(IReadOnlyCollection<Guid> recipients, ChatMessageDto message)
    {
        ArgumentNullException.ThrowIfNull(message);
        live.Send(recipients, "ChatMessageChanged", message);
    }

    /// <inheritdoc />
    public void ChatChanged(IReadOnlyCollection<Guid> recipients, Guid chatId) => live.Send(recipients, "ChatChanged", chatId);

    /// <inheritdoc />
    public void ChatRemoved(IReadOnlyCollection<Guid> recipients, Guid chatId) => live.Send(recipients, "ChatRemoved", chatId);

    /// <inheritdoc />
    public void HistoryCleared(IReadOnlyCollection<Guid> recipients, Guid chatId) => live.Send(recipients, "ChatHistoryCleared", chatId);

    /// <inheritdoc />
    public void Read(IReadOnlyCollection<Guid> recipients, Guid chatId, Guid userId, long sequence)
        => live.Send(recipients, "ChatRead", chatId, userId, sequence);
}
