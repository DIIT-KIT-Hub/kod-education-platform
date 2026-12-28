using System.ComponentModel.DataAnnotations;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// Body of <c>POST /api/v1/chats/direct</c>.
/// </summary>
/// <param name="UserId">The person to chat with.</param>
/// <param name="Email">
/// The e-mail address of that person, as the people picker answered it. Only a guest of the organization needs it, and only
/// to begin a chat with somebody they share none with: the picker shows a guest such a person by the whole address alone,
/// so the address, not an identifier met elsewhere, is what lets them write.
/// </param>
public sealed record OpenDirectChatRequestDto(Guid UserId, [Display(Name = "Електронна пошта")][MaxLength(User.EmailMaxLength)] string? Email = null);
