using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// Body of <c>POST /api/v1/chats/{id}/members</c>.
/// </summary>
/// <param name="UserIds">The people to add.</param>
public sealed record ChatMembersRequestDto([Display(Name = "Учасники")][Required][MinLength(1)][MaxLength(Chat.MaxMembers)] IReadOnlyList<Guid> UserIds);
