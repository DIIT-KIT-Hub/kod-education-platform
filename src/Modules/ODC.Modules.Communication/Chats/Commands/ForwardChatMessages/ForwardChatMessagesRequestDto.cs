using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;

/// <summary>
/// Body of <c>POST /api/v1/chats/{id}/forward</c>.
/// </summary>
/// <param name="SourceChatId">The chat of the messages.</param>
/// <param name="MessageIds">The messages to forward.</param>
public sealed record ForwardChatMessagesRequestDto(Guid SourceChatId, [Display(Name = "Повідомлення")][Required][MinLength(1)][MaxLength(ForwardChatMessagesRequestDto.MaxMessages)] IReadOnlyList<Guid> MessageIds)
{
    /// <summary>
    /// The most messages forwarded at once.
    /// </summary>
    internal const int MaxMessages = 100;
}
