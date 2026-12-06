using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class OpenDirectChatHandler(OrganizationDbContext db, TimeProvider timeProvider, ChatService room) : IRequestHandler<OpenDirectChatCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(OpenDirectChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        if (room.Me is not { } me)
        {
            return Error.Forbidden();
        }

        if (userId == me)
        {
            return Error.Validation(Texts.T("Не можна почати чат із самим собою."));
        }

        var key = Chat.DirectKeyOf(me, userId);
        var existing = await db.Chats.Where(c => c.DirectKey == key).Select(static c => (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id)
        {
            return id;
        }

        if (await room.CheckPeopleAsync([userId], cancellationToken) is { } invalid)
        {
            return invalid;
        }

        var chat = Chat.Direct(me, userId, timeProvider.GetUtcNow());
        await room.AdmitPeopleAsync([userId], cancellationToken);
        db.Chats.Add(chat);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The other person opened the same chat at the same moment.
            db.DiscardChanges();
            return await db.Chats.Where(c => c.DirectKey == key).Select(static c => c.Id).FirstAsync(cancellationToken);
        }

        return chat.Id;
    }
}
