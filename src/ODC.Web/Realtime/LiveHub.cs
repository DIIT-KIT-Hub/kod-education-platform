using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Web.Realtime;

/// <summary>
/// The one real-time connection of the client application (SignalR). Chat messages go to the connections of the
/// members (users, not groups: the members are read from the database for every message). Every change itself goes
/// through the REST API (antiforgery, validation); the hub only pushes chat events and notifications to a signed-in user
/// (<see cref="LiveMessages"/>, the modules name the client methods) and lets them tell the members of a chat that they
/// are typing. The news discussion has no live updates: pages read
/// it on demand. A connection
/// closes when its access token expires and the client reconnects with a fresh one, and as soon as its sign-in ends
/// (<see cref="LiveConnections"/>: at once on the server that ended it, within half a minute on another).
/// </summary>
/// <param name="services">The services of the call: the handlers are resolved inside the methods, after the call got the
/// organization of its connection (<c>OrganizationHubFilter</c>; the hub is created before the filters run).</param>
/// <param name="connections">The open connections of each person.</param>
/// <param name="typing">The typing signals of each person.</param>
[Authorize]
public sealed class LiveHub(IServiceProvider services, LiveConnections connections, TypingSignals typing) : Hub
{
    /// <summary>
    /// The address of the hub (under the API: 401 without a sign-in, 403 until the account setup is finished).
    /// </summary>
    public const string Route = ApiRoutes.Root + "/live";

    /// <summary>
    /// Accepts connections from the application's own pages only (the cookies of a signed-in user must not let another
    /// site listen), and of one person only as many as <see cref="LiveConnections"/> allows: the negotiation refuses the next
    /// one already (<see cref="LiveConnectionLimitMiddleware"/>), this decides for those that came at the same time or skipped it.
    /// A token always names its sign-in; one that did not would stand for none, and the next check would close it.
    /// </summary>
    /// <returns>A task that completes when the connection is set up.</returns>
    public override Task OnConnectedAsync()
    {
        // Refused before the hub already (HubOriginMiddleware); a hub mapped without it stays closed to other sites.
        var foreign = Context.GetHttpContext() is not { } context || HubOriginMiddleware.IsForeign(context.Request);
        if (foreign || (Context.User?.UserId is { } person && !connections.TryAdd(person, Context.User.SignInId ?? Guid.Empty, Context.ConnectionId, Context.Abort)))
        {
            Context.Abort();
        }

        return base.OnConnectedAsync();
    }

    /// <summary>
    /// Gives the connection's place back.
    /// </summary>
    /// <param name="exception">Why it closed, if by a failure.</param>
    /// <returns>A task that completes when the connection is forgotten.</returns>
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.User?.UserId is { } person)
        {
            connections.Remove(person, Context.ConnectionId);
        }

        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Tells the other members of a chat that the user is typing (<see cref="TypingSignals"/>: at most once in two seconds).
    /// The permission of the connection is the one it was opened with, so it only saves a read; whether the user belongs to
    /// those who hear of the chat now is the answer of <see cref="GetChatMemberIdsQuery"/>.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <returns>A task that completes when the signal is sent.</returns>
    public async Task Typing(Guid chatId)
    {
        var user = Context.User;
        if (user?.HasPermission(Permissions.Chats.Use) != true || user.UserId is not { } me)
        {
            return;
        }

        if (!typing.TryPass(me, chatId))
        {
            return;
        }

        var members = await services.GetRequiredService<IRequestHandler<GetChatMemberIdsQuery, IReadOnlyList<Guid>?>>().HandleAsync(new GetChatMemberIdsQuery(chatId), Context.ConnectionAborted);
        if (members is null)
        {
            return;
        }

        var others = members.Where(id => id != me).Select(static id => id.ToString()).ToList();
        await Clients.Users(others).SendAsync("ChatTyping", chatId, new UserRefDto(me, user.FullName, user.PhotoId), Context.ConnectionAborted);
    }
}
