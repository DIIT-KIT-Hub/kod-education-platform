using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Commands.EditChatMessage;

/// <summary>
/// Body of <c>PUT /api/v1/chats/{id}/messages/{messageId}</c>.
/// </summary>
/// <param name="Body">The HTML of the editor.</param>
public sealed record ChatMessageRequestDto([Display(Name = "Текст")][Required][MaxLength(ChatMessage.BodyMaxLength)] string Body);
