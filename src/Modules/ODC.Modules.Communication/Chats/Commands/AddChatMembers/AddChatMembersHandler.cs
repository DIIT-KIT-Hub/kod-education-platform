using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// Handles the request. A member of the organization adds people; a guest let into the chat adds nobody, neither the
/// organization's own people nor another guest (review TEN-N3).
/// </summary>
/// <param name="timeProvider">The clock.</param>
/// <param name="organization">Why the user acts in the organization.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class AddChatMembersHandler(TimeProvider timeProvider, OrganizationContext organization, ChatService room) : IRequestHandler<AddChatMembersCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AddChatMembersCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var userIds = request.UserIds;
        ArgumentNullException.ThrowIfNull(userIds, nameof(request));
        var invalid = await room.CheckPeopleAsync(userIds, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        async Task<ChatService.ChatChange?> AddMembersAsync(Chat chat, Guid actor)
        {
            // Asked here, once the chat is known to be the person's: another chat's identifier stays "not found".
            if (organization.Access == OrganizationAccess.Guest)
            {
                throw new DomainException(Texts.T("Гість організації не може додавати людей до чату. Попросіть про це когось із її працівників."));
            }

            var added = chat.AddMembers(userIds, timeProvider.GetUtcNow());
            if (added.Count == 0)
            {
                return null;
            }

            await room.AdmitPeopleAsync(added, cancellationToken);
            return new ChatService.ChatChange(ChatEvent.MembersAdded, await room.GetNamesAsync(added, cancellationToken), []);
        }

        var result = await room.UpdateChatAsync(chatId, AddMembersAsync, cancellationToken);
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}
