using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.Web.Realtime;

namespace ODC.Web.UnitTests.Realtime;

/// <summary>
/// The SignalR hub (own-origin connections only, typing signals only to the other members of a chat and not too often),
/// the host's live messages that push the modules' changes to the open pages without ever failing or delaying the
/// request that made them, and the modules' senders (the client method names and arguments the pages listen to).
/// </summary>
public sealed class RealtimeTests
{
    /// <summary>
    /// The signed-in user of the connection.
    /// </summary>
    private static readonly Guid Me = Guid.NewGuid();

    /// <summary>
    /// What the clients received (<c>target: method(arguments)</c>).
    /// </summary>
    private readonly List<string> _sent = [];

    /// <summary>
    /// The group changes of the hub.
    /// </summary>
    private readonly List<string> _groups = [];

    /// <summary>
    /// The open connections of the server.
    /// </summary>
    private readonly LiveConnections _connections = new(Options.Create(new RateLimitOptions()));

    /// <summary>
    /// The typing signals of the server.
    /// </summary>
    private readonly TypingSignals _typing = new(new FakeTimeProvider());

    [Theory]
    [InlineData("https://cabinet.example.com", false)]
    [InlineData("HTTPS://CABINET.EXAMPLE.COM", false)]
    [InlineData("", false)]
    [InlineData("https://evil.example.com", true)]
    [InlineData("http://cabinet.example.com", true)]
    [InlineData("https://cabinet.example.com:8443", true)]
    public async Task Only_connections_from_the_cabinet_itself_stay_open(string origin, bool aborted)
    {
        var context = Caller(Permissions.Chats.Use);
        context.Http!.Request.Headers.Origin = origin;
        var hub = Hub(context);

        await hub.OnConnectedAsync();

        Assert.Equal(aborted, context.Aborted);
    }

    [Fact]
    public async Task A_connection_without_an_HTTP_request_is_closed()
    {
        var context = Caller(Permissions.Chats.Use);
        context.Http = null;

        await Hub(context).OnConnectedAsync();

        Assert.True(context.Aborted);
    }

    [Fact]
    public async Task Typing_is_signalled_to_the_other_members_only_with_the_typist()
    {
        var chat = Guid.NewGuid();
        var other = Guid.NewGuid();

        await Hub(Caller(Permissions.Chats.Use), members: [Me, other]).Typing(chat);

        Assert.Equal([$"users {other}: ChatTyping({chat}, {Me}, Тест Користувач)"], _sent);
    }

    [Fact]
    public async Task Typing_is_signalled_at_most_every_two_seconds_whatever_the_number_of_connections()
    {
        var chat = Guid.NewGuid();

        await Hub(Caller(Permissions.Chats.Use), members: [Me, Guid.NewGuid()]).Typing(chat);
        await Hub(Caller(Permissions.Chats.Use), members: [Me, Guid.NewGuid()]).Typing(chat);

        Assert.Single(_sent);
    }

    [Fact]
    public async Task A_connection_over_the_limit_of_the_person_is_closed_and_a_closed_one_gives_its_place_back()
    {
        // Every connection of these tests has one identifier, so the places are taken here.
        for (var i = 0; i < new RateLimitOptions().LiveConnections; i++)
        {
            Assert.True(_connections.TryAdd(Me, Guid.NewGuid(), $"open-{i}", static () => { }));
        }

        var refused = Caller(Permissions.Chats.Use);
        await Hub(refused).OnConnectedAsync();
        await Hub(refused).OnDisconnectedAsync(null);
        Assert.True(refused.Aborted);

        _connections.Remove(Me, "open-0");
        var admitted = Caller(Permissions.Chats.Use);
        await Hub(admitted).OnConnectedAsync();
        Assert.False(admitted.Aborted);
        Assert.True(_connections.IsFull(Me));
        await Hub(admitted).OnDisconnectedAsync(null);
        Assert.False(_connections.IsFull(Me));
    }

    [Fact]
    public async Task A_connection_closes_when_its_sign_in_ends()
    {
        // Review PIPE-04: it went on receiving until its access token expired.
        var signIn = Guid.NewGuid();
        var context = Caller(Permissions.Chats.Use);
        ((ClaimsIdentity)context.CurrentUser.Identity!).AddClaim(new Claim(AppClaimTypes.SessionId, signIn.ToString()));
        await Hub(context).OnConnectedAsync();

        _connections.Close(Guid.NewGuid());
        _connections.CloseAll(Me, signIn);
        Assert.False(context.Aborted);

        _connections.Close(signIn);
        Assert.True(context.Aborted);
    }

    [Fact]
    public async Task Typing_in_a_chat_the_user_is_not_a_member_of_signals_nothing()
    {
        await Hub(Caller(Permissions.Chats.Use), members: null).Typing(Guid.NewGuid());

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Typing_without_the_chat_permission_or_a_user_id_signals_nothing()
    {
        await Hub(Caller(Permissions.Documents.View), members: [Me, Guid.NewGuid()]).Typing(Guid.NewGuid());
        var anonymous = Caller(Permissions.Chats.Use);
        anonymous.CurrentUser = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Permission, Permissions.Chats.Use)], "test"));
        await Hub(anonymous, members: [Guid.NewGuid()]).Typing(Guid.NewGuid());

        Assert.Empty(_sent);
    }

    [Fact]
    public void Chat_changes_go_to_the_given_members_with_the_full_message()
    {
        var events = new LiveChatEvents(new RecordingLive(_sent));
        var chat = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var message = Message(chat);

        events.MessageAdded([a, b], message);
        events.MessageChanged([a], message);
        events.ChatChanged([a], chat);
        events.ChatRemoved([a], chat);
        events.HistoryCleared([a], chat);
        events.Read([b], chat, a, 42);

        Assert.Equal(
            [
                $"users {a},{b}: ChatMessageAdded({message.Id})",
                $"users {a}: ChatMessageChanged({message.Id})",
                $"users {a}: ChatChanged({chat})",
                $"users {a}: ChatRemoved({chat})",
                $"users {a}: ChatHistoryCleared({chat})",
                $"users {b}: ChatRead({chat}, {a}, 42)",
            ],
            _sent);
    }

    [Fact]
    public void Live_messages_go_to_the_users_with_the_method_and_its_arguments()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var chat = Guid.NewGuid();

        new LiveMessages(Context(), NullLogger<LiveMessages>.Instance).Send([a, b], "ChatRead", chat, a, 7L);

        Assert.Equal([$"users {a},{b}: ChatRead({chat}, {a}, 7)"], _sent);
    }

    [Fact]
    public void A_live_message_without_recipients_sends_nothing()
    {
        new LiveMessages(Context(), NullLogger<LiveMessages>.Instance).Send([], "ChatChanged", Guid.NewGuid());

        Assert.Empty(_sent);
    }

    [Fact]
    public void A_message_to_everyone_goes_to_every_open_page()
    {
        new LiveMessages(Context(), NullLogger<LiveMessages>.Instance).SendToEveryone("MaintenanceChanged");
        new LiveMessages(Context(fail: true), NullLogger<LiveMessages>.Instance).SendToEveryone("MaintenanceChanged");

        Assert.Equal(["all: MaintenanceChanged()"], _sent);
    }

    [Fact]
    public void Notifications_go_to_their_user_with_the_unread_count()
    {
        var events = new LiveNotificationEvents(new RecordingLive(_sent));
        var user = Guid.NewGuid();
        var notification = new NotificationDto(Guid.NewGuid(), NotificationKind.TicketReply, null, Guid.NewGuid(), "Запит № 5", null, null, "/requests/x", 1, DateTimeOffset.UnixEpoch, null, Guid.NewGuid(), "ORG");

        events.Received(user, notification, 3);
        events.Changed(user, 0);

        Assert.Equal([$"users {user}: NotificationReceived({notification.Id}, 3)", $"users {user}: NotificationsChanged(0)"], _sent);
    }

    [Fact]
    public void A_failing_connection_never_fails_the_request_that_made_the_change()
    {
        var live = new LiveMessages(Context(fail: true), NullLogger<LiveMessages>.Instance);

        new LiveChatEvents(live).MessageAdded([Guid.NewGuid()], Message(Guid.NewGuid()));
        new LiveNotificationEvents(live).Changed(Guid.NewGuid(), 1);

        Assert.Empty(_sent);
    }

    /// <summary>
    /// Describes an argument of a call: an identifier for the records, the person of a typing signal.
    /// </summary>
    /// <param name="argument">The argument.</param>
    /// <returns>The description.</returns>
    private static string Describe(object? argument) => argument switch
    {
        ChatMessageDto message => message.Id.ToString(),
        NotificationDto notification => notification.Id.ToString(),
        UserRefDto user => $"{user.Id}, {user.FullName}",
        _ => Convert.ToString(argument, System.Globalization.CultureInfo.InvariantCulture) ?? "null",
    };

    /// <summary>
    /// A chat message to send.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <returns>The message.</returns>
    private static ChatMessageDto Message(Guid chat)
        => new(Guid.NewGuid(), chat, 1, new UserRefDto(Me, "Тест Користувач", null), ChatMessageKind.Text, null, "<p>Привіт</p>", "Привіт", DateTimeOffset.UnixEpoch, null, false, null, [], []);

    /// <summary>
    /// The connection of the signed-in user with the given permission, from the cabinet's own origin.
    /// </summary>
    /// <param name="permission">The permission of the user.</param>
    /// <returns>The connection.</returns>
    private static FakeCallerContext Caller(string permission)
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("cabinet.example.com");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(AppClaimTypes.Subject, Me.ToString()),
                new Claim(AppClaimTypes.FullName, "Тест Користувач"),
                new Claim(AppClaimTypes.Permission, permission),
            ],
            "test"));
        return new FakeCallerContext(user, http);
    }

    /// <summary>
    /// The hub for a connection.
    /// </summary>
    /// <param name="context">The connection.</param>
    /// <param name="members">The members of the chat asked about (null: the user is not a member).</param>
    /// <returns>The hub.</returns>
    private LiveHub Hub(FakeCallerContext context, IReadOnlyList<Guid>? members = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IRequestHandler<GetChatMemberIdsQuery, IReadOnlyList<Guid>?>>(new Answer<GetChatMemberIdsQuery, IReadOnlyList<Guid>?>(members))
            .BuildServiceProvider();
        return new(services, _connections, _typing)
        {
            Context = context,
            Clients = new FakeClients(_sent, fail: false),
            Groups = new FakeGroups(_groups),
        };
    }

    /// <summary>
    /// The hub context the senders use.
    /// </summary>
    /// <param name="fail">Whether every send fails (a dropped connection).</param>
    /// <returns>The hub context.</returns>
    private FakeHubContext Context(bool fail = false) => new(new FakeClients(_sent, fail), new FakeGroups(_groups));

    /// <summary>
    /// A handler with a fixed answer.
    /// </summary>
    /// <typeparam name="TRequest">The request type.</typeparam>
    /// <typeparam name="TResponse">The response type.</typeparam>
    /// <param name="answer">The answer.</param>
    private sealed class Answer<TRequest, TResponse>(TResponse answer) : IRequestHandler<TRequest, TResponse>
        where TRequest : IRequest<TResponse>
    {
        /// <inheritdoc />
        public Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken) => Task.FromResult(answer);
    }

    /// <summary>
    /// A connection of the hub.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="http">The HTTP request that opened the connection.</param>
    private sealed class FakeCallerContext(ClaimsPrincipal user, HttpContext? http) : HubCallerContext
    {
        /// <summary>
        /// Gets or sets the HTTP request that opened the connection.
        /// </summary>
        public HttpContext? Http { get; set; } = http;

        /// <summary>
        /// Gets a value indicating whether the connection was closed.
        /// </summary>
        public bool Aborted { get; private set; }

        /// <inheritdoc />
        public override string ConnectionId => "conn-1";

        /// <inheritdoc />
        public override string? UserIdentifier => User?.FindFirst(AppClaimTypes.Subject)?.Value;

        /// <inheritdoc />
        public override ClaimsPrincipal? User => CurrentUser;

        /// <summary>
        /// Gets or sets the signed-in user.
        /// </summary>
        public ClaimsPrincipal CurrentUser { get; set; } = user;

        /// <inheritdoc />
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

        /// <inheritdoc />
        public override IFeatureCollection Features
        {
            get
            {
                var features = new FeatureCollection();
                features.Set<IHttpContextFeature>(new HttpContextFeature { HttpContext = Http });
                return features;
            }
        }

        /// <inheritdoc />
        public override CancellationToken ConnectionAborted => TestContext.Current.CancellationToken;

        /// <inheritdoc />
        public override void Abort() => Aborted = true;
    }

    /// <summary>
    /// The HTTP request of a connection.
    /// </summary>
    private sealed class HttpContextFeature : IHttpContextFeature
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; }
    }

    /// <summary>
    /// The group manager, recording the changes.
    /// </summary>
    /// <param name="log">The record.</param>
    private sealed class FakeGroups(List<string> log) : IGroupManager
    {
        /// <inheritdoc />
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            log.Add($"+ {connectionId} {groupName}");
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            log.Add($"- {connectionId} {groupName}");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The live messages of the modules, recorded as the clients would receive them.
    /// </summary>
    /// <param name="log">The record.</param>
    private sealed class RecordingLive(List<string> log) : ILiveMessages
    {
        /// <inheritdoc />
        public void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments)
        {
            if (users.Count > 0)
            {
                log.Add($"users {string.Join(',', users)}: {method}({string.Join(", ", arguments.Select(Describe))})");
            }
        }

        /// <inheritdoc />
        public void SendToEveryone(string method, params object?[] arguments) => log.Add($"all: {method}({string.Join(", ", arguments.Select(Describe))})");
    }

    /// <summary>
    /// The hub context of the live messages.
    /// </summary>
    /// <param name="clients">The clients.</param>
    /// <param name="groups">The groups.</param>
    private sealed class FakeHubContext(FakeClients clients, IGroupManager groups) : IHubContext<LiveHub>
    {
        /// <inheritdoc />
        public IHubClients Clients => clients;

        /// <inheritdoc />
        public IGroupManager Groups => groups;
    }

    /// <summary>
    /// The clients of the hub: every target is a recording client.
    /// </summary>
    /// <param name="log">The record.</param>
    /// <param name="fail">Whether every send fails.</param>
    private sealed class FakeClients(List<string> log, bool fail) : IHubCallerClients, IHubClients
    {
        /// <inheritdoc />
        public IClientProxy All => To("all");

        /// <inheritdoc />
        public ISingleClientProxy Caller => To("caller");

        /// <inheritdoc />
        IClientProxy IHubCallerClients<IClientProxy>.Caller => Caller;

        /// <inheritdoc />
        public IClientProxy Others => To("others");

        /// <inheritdoc />
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => To("all-except");

        /// <inheritdoc />
        public ISingleClientProxy Client(string connectionId) => To($"client {connectionId}");

        /// <inheritdoc />
        IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => Client(connectionId);

        /// <inheritdoc />
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => To($"clients {string.Join(',', connectionIds)}");

        /// <inheritdoc />
        public IClientProxy Group(string groupName) => To($"group {groupName}");

        /// <inheritdoc />
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => To($"group-except {groupName}");

        /// <inheritdoc />
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => To($"groups {string.Join(',', groupNames)}");

        /// <inheritdoc />
        public IClientProxy OthersInGroup(string groupName) => To($"others-in {groupName}");

        /// <inheritdoc />
        public IClientProxy User(string userId) => To($"user {userId}");

        /// <inheritdoc />
        public IClientProxy Users(IReadOnlyList<string> userIds) => To($"users {string.Join(',', userIds)}");

        /// <summary>
        /// A recording client for a target.
        /// </summary>
        /// <param name="target">The target.</param>
        /// <returns>The client.</returns>
        private RecordingClient To(string target) => new(log, target, fail);
    }

    /// <summary>
    /// A client that records the calls (or fails them).
    /// </summary>
    /// <param name="log">The record.</param>
    /// <param name="target">The target of the calls.</param>
    /// <param name="fail">Whether every call fails.</param>
    private sealed class RecordingClient(List<string> log, string target, bool fail) : ISingleClientProxy
    {
        /// <inheritdoc />
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            if (fail)
            {
                return Task.FromException(new IOException("The connection is gone."));
            }

            log.Add($"{target}: {method}({string.Join(", ", args.Select(Describe))})");
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<T> InvokeCoreAsync<T>(string method, object?[] args, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
