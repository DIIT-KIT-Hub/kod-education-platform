using ODC.Modules.Communication.Chats.Commands.AddChatMembers;
using ODC.Modules.Communication.Chats.Commands.ClearChatHistory;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Commands.DeleteChat;
using ODC.Modules.Communication.Chats.Commands.DeleteChatMessage;
using ODC.Modules.Communication.Chats.Commands.EditChatMessage;
using ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;
using ODC.Modules.Communication.Chats.Commands.HideChatMessage;
using ODC.Modules.Communication.Chats.Commands.MarkChatRead;
using ODC.Modules.Communication.Chats.Commands.OpenDirectChat;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;
using ODC.Modules.Communication.Chats.Commands.RemoveChatMember;
using ODC.Modules.Communication.Chats.Commands.RenameChat;
using ODC.Modules.Communication.Chats.Queries.DownloadChatAttachment;
using ODC.Modules.Communication.Chats.Queries.GetChat;
using ODC.Modules.Communication.Chats.Queries.GetChatMessages;
using ODC.Modules.Communication.Chats.Queries.ListChats;
using ODC.Modules.Communication.Chats.Queries.SearchChatPeople;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.Chats.Endpoints;

/// <summary>
/// One-to-one and group chats, their people and their messages.
/// </summary>
internal static class ChatsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/chats</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapChats(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/chats")
            .WithTags("Chats")
            .RequirePermission(Permissions.Chats.Use)
            .MapEndpoint<ListChatsEndpoint>()
            .MapEndpoint<SearchChatPeopleEndpoint>()
            .MapEndpoint<OpenDirectChatEndpoint>()
            .MapEndpoint<CreateGroupChatEndpoint>()
            .MapEndpoint<GetChatEndpoint>()
            .MapEndpoint<RenameChatEndpoint>()
            .MapEndpoint<DeleteChatEndpoint>()
            .MapEndpoint<ClearChatHistoryEndpoint>()
            .MapEndpoint<MarkChatReadEndpoint>()
            .MapEndpoint<AddChatMembersEndpoint>()
            .MapEndpoint<RemoveChatMemberEndpoint>()
            .MapEndpoint<GetChatMessagesEndpoint>()
            .MapEndpoint<PostChatMessageEndpoint>()
            .MapEndpoint<EditChatMessageEndpoint>()
            .MapEndpoint<DeleteChatMessageEndpoint>()
            .MapEndpoint<HideChatMessageEndpoint>()
            .MapEndpoint<ForwardChatMessagesEndpoint>()
            .MapEndpoint<ReactToChatMessageEndpoint>()
            .MapEndpoint<DownloadChatAttachmentEndpoint>()
            .MapEndpoint<DownloadChatAttachmentThumbnailEndpoint>();
}
