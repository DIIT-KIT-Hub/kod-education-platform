using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.Chats.Commands.MarkChatRead;

/// <summary>
/// Body of <c>PUT /api/v1/chats/{id}/read</c>.
/// </summary>
/// <param name="Sequence">The number of the last read message.</param>
public sealed record ChatReadRequestDto([Display(Name = "Номер повідомлення")][Range(0, long.MaxValue)] long Sequence);
