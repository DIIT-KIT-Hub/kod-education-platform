using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.CreateGroupChat;

/// <summary>
/// Handles the request. Only a member of the organization begins a group: a guest, who adds nobody to a group they were
/// let into, brings nobody together in a new one either (review TEN-N3); they write one to one to the
/// people they already share a chat with.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="organization">Why the user acts in the organization.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class CreateGroupChatHandler(OrganizationDbContext db, IChatEvents events, TimeProvider timeProvider, OrganizationContext organization, ChatService room) : IRequestHandler<CreateGroupChatCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateGroupChatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var title = request.Title;
        var memberIds = request.MemberIds;
        ArgumentNullException.ThrowIfNull(memberIds, nameof(request));
        if (room.Me is not { } me)
        {
            return Error.Forbidden();
        }

        if (organization.Access == OrganizationAccess.Guest)
        {
            return Error.Validation(Texts.T("Гість організації не може створювати групові чати. Попросіть про це когось із її працівників."));
        }

        var invalid = await room.CheckPeopleAsync(memberIds, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        try
        {
            var moment = timeProvider.GetUtcNow();
            var chat = Chat.Group(me, title, memberIds, moment);
            await room.AdmitPeopleAsync(memberIds, cancellationToken);
            db.Chats.Add(chat);
            var created = new ChatMessage(chat.Id, chat.NextSequence(moment), me, ChatEvent.Created, chat.Title);
            db.ChatMessages.Add(created);
            chat.MemberOf(me)!.MarkRead(created.Sequence);
            await db.SaveChangesAsync(cancellationToken);
            events.ChatChanged(await room.GetAudienceAsync(chat.Id, cancellationToken, memberIds), chat.Id);
            return chat.Id;
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
    }
}
