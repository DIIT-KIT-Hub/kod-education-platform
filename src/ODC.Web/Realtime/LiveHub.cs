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
/// closes when its access token expires and the client reconnects with a fresh one, so a revoked sign-in stops
/// receiving within minutes.
/// </summary>
/// <param name="services">The services of the call: the handlers are resolved inside the methods, after the call got the
/// organization of its connection (<c>OrganizationHubFilter</c>; the hub is created before the filters run).</param>
[Authorize]
public sealed class LiveHub(IServiceProvider services) : Hub
{
    /// <summary>
    /// The address of the hub (under the API: 401 without a sign-in, 403 until the account setup is finished).
    /// </summary>
    public const string Route = ApiRoutes.Root + "/live";

    /// <summary>
    /// The connection item with the moment of the last typing signal.
    /// </summary>
    private const string TypingItem = "odc:typing";

    /// <summary>
    /// The shortest interval between two typing signals of one page, in milliseconds.
    /// </summary>
    private const long TypingInterval = 2000;

    /// <summary>
    /// Accepts connections from the application's own pages only (the cookies of a signed-in user must not let another
    /// site listen).
    /// </summary>
    /// <returns>A task that completes when the connection is set up.</returns>
    public override Task OnConnectedAsync()
    {
        var request = Context.GetHttpContext()?.Request;
        var origin = request?.Headers.Origin.ToString();
        if (request is null || (!string.IsNullOrEmpty(origin) && !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)))
        {
            Context.Abort();
        }

        return base.OnConnectedAsync();
    }

    /// <summary>
    /// Tells the other members of a chat that the user is typing (at most once in two seconds per page).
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

        var now = Environment.TickCount64;
        if (Context.Items.TryGetValue(TypingItem, out var last) && last is long previous && now - previous < TypingInterval)
        {
            return;
        }

        Context.Items[TypingItem] = now;
        var members = await services.GetRequiredService<IRequestHandler<GetChatMemberIdsQuery, IReadOnlyList<Guid>?>>().HandleAsync(new GetChatMemberIdsQuery(chatId), Context.ConnectionAborted);
        if (members is null)
        {
            return;
        }

        var others = members.Where(id => id != me).Select(static id => id.ToString()).ToList();
        await Clients.Users(others).SendAsync("ChatTyping", chatId, new UserRefDto(me, user.FullName, user.PhotoId), Context.ConnectionAborted);
    }
}
