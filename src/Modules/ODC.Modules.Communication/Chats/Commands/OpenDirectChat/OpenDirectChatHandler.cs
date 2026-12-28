using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// Handles the request. A guest of the organization begins a chat only with whom the people picker shows them
/// (<c>SearchChatPeople</c>): a person they already share a chat with here, or one they name by the whole e-mail address,
/// which the request then carries. An identifier alone — met in a document's route or a link — is refused like one that
/// names nobody, so identifiers gathered elsewhere neither open the organization's people to a guest nor tell who they
/// are (security test of 2026-12-28, S7-01).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="organization">Why the user acts in the organization.</param>
/// <param name="room">The shared chat rules.</param>
/// <param name="events">Tells the open pages of a conversation opened again.</param>
internal sealed class OpenDirectChatHandler(OrganizationDbContext db, TimeProvider timeProvider, OrganizationContext organization, ChatService room, IChatEvents events)
    : IRequestHandler<OpenDirectChatCommand, Result<Guid>>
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
            return await ReturnAsync(id, cancellationToken);
        }

        if (organization.Access == OrganizationAccess.Guest
            && !await room.GetCompanions(me).ContainsAsync(userId, cancellationToken)
            && !await IsNamedByAddressAsync(userId, request.Email, cancellationToken))
        {
            return ChatService.NotToBeWritten();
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
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // The other person opened the same chat at the same moment.
            db.DiscardChanges();
            return await db.Chats.Where(c => c.DirectKey == key).Select(static c => c.Id).FirstAsync(cancellationToken);
        }

        return chat.Id;
    }

    /// <summary>
    /// Whether an address is the whole e-mail address of a person who uses the chats of this organization: what the
    /// people picker asks of a guest before it shows them somebody they share no chat with.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="email">The address the request carries, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the address names that person.</returns>
    private async Task<bool> IsNamedByAddressAsync(Guid userId, string? email, CancellationToken cancellationToken)
        => EmailAddress.Normalize(email?.Trim()) is { } address
            && await (await room.GetChatUsersAsync(cancellationToken)).AnyAsync(u => u.Id == userId && u.Email == address, cancellationToken);

    /// <summary>
    /// Opens a one-to-one chat that exists. When one of its people left the organization, the conversation opens again
    /// only as a new one would: they must be allowed to chat here (a member, or a person of another organization a
    /// member lets in), so nobody who left brings the history back on their own.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat, or why it cannot be opened.</returns>
    private async Task<Result<Guid>> ReturnAsync(Guid chatId, CancellationToken cancellationToken)
    {
        var gone = await db.ChatMembers.IgnoreQueryFilters().Where(m => m.ChatId == chatId && m.LeftAt != null).ToListAsync(cancellationToken);
        if (gone.Count == 0)
        {
            return chatId;
        }

        List<Guid> people = [.. gone.Select(static m => m.UserId)];
        if (await room.CheckPeopleAsync(people, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        await room.AdmitPeopleAsync(people, cancellationToken);
        var moment = timeProvider.GetUtcNow();
        foreach (var member in gone)
        {
            member.Return(moment);
        }

        await db.SaveChangesAsync(cancellationToken);
        events.ChatChanged(await room.GetAudienceAsync(chatId, cancellationToken, people), chatId);
        return chatId;
    }
}
