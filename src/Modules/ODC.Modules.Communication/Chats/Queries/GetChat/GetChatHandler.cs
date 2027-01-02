using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class GetChatHandler(OrganizationDbContext db, ChatService room, PositionDirectory directory) : IRequestHandler<GetChatQuery, Result<ChatDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<ChatDetailsDto>> HandleAsync(GetChatQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var chat = await db.Chats
            .AsNoTracking()
            .Where(c => c.Id == chatId && c.Members.Any(m => m.UserId == me))
            .Select(static c => new { c.Id, c.Kind, c.Title, c.LastSequence, c.DealRoomId, c.IsClosed })
            .FirstOrDefaultAsync(cancellationToken);
        if (chat is null)
        {
            return ChatService.NotFound();
        }

        // The other person of a one-to-one chat who left the organization is still shown (the chat is history now).
        var members = await db.ChatMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.ChatId == chatId)
            .Select(static m => new
            {
                Person = new ChatService.PersonRow(m.UserId, m.User!.LastName, m.User.FirstName, m.User.MiddleName, m.User.PhotoId),
                m.Role,
                m.LastReadSequence,
                m.User.IsActive,
                HasLeft = m.LeftAt != null,
            })
            .ToListAsync(cancellationToken);

        var positions = await directory.GetPrimaryAsync(members.Select(static m => m.Person.Id), cancellationToken);
        var list = members
            .OrderByDescending(static m => m.Role)
            .ThenBy(static m => m.Person.LastName, StringComparer.CurrentCulture)
            .ThenBy(static m => m.Person.FirstName, StringComparer.CurrentCulture)
            .Select(m => new ChatMemberDto(m.Person.ToRef(), m.Role, positions.GetValueOrDefault(m.Person.Id)?.InUnit, m.LastReadSequence, m.IsActive, m.HasLeft))
            .ToList();
        var myRole = members.First(m => m.Person.Id == me).Role;
        return new ChatDetailsDto(chat.Id, chat.Kind, chat.Title, list, chat.LastSequence, myRole, chat.DealRoomId, chat.IsClosed);
    }
}
