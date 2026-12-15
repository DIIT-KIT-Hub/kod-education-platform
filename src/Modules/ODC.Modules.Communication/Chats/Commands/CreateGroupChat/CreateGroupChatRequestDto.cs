using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Commands.CreateGroupChat;

/// <summary>
/// Body of <c>POST /api/v1/chats</c>: a group chat.
/// </summary>
/// <param name="Title">The title, or empty to show the members' names.</param>
/// <param name="MemberIds">The other members.</param>
public sealed record CreateGroupChatRequestDto(
    [Display(Name = "Назва чату")][MaxLength(Chat.TitleMaxLength)] string? Title,
    [Display(Name = "Учасники")][Required][MaxLength(Chat.MaxMembers)] IReadOnlyList<Guid> MemberIds);
