using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// Body of <c>PUT /api/v1/chats/{id}/title</c>.
/// </summary>
/// <param name="Title">The new title, or empty to show the members' names.</param>
public sealed record ChatTitleRequestDto([Display(Name = "Назва чату")][MaxLength(Chat.TitleMaxLength)] string? Title);
