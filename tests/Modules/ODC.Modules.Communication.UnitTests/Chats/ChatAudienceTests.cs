using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// Who hears of a chat (audit OBJ-02): the live events and the notifications follow one rule, so a person whose right to
/// the chats was taken away reads no message past the API's refusal, and finds the chats again when the right returns.
/// </summary>
public sealed class ChatAudienceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatAudienceTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public ChatAudienceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_member_without_the_right_to_chats_hears_nothing_until_it_returns()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var group = (await a.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id, _world.EmployeeS.Id], Token)).Ok();
        await DenyChatsAsync(_world.EmployeeB.Id, denied: true);
        _world.ChatEvents.Added.Clear();

        (await a.SendAsync(group, Text("Таємне"), Token)).Ok();

        Assert.Equal(new[] { _world.EmployeeA.Id, _world.EmployeeS.Id }.Order(), Assert.Single(_world.ChatEvents.Added).Recipients.Order());
        Assert.DoesNotContain(_world.NotificationEvents.Received, r => r.UserId == _world.EmployeeB.Id);
        Assert.Equal(0, await _world.As(_world.EmployeeB).SendAsync(new CountUnreadNotificationsQuery()));
        Assert.Equal(1, await _world.As(_world.EmployeeS).SendAsync(new CountUnreadNotificationsQuery()));

        // They stayed a member: with the right the chat is there again, whole.
        await DenyChatsAsync(_world.EmployeeB.Id, denied: false);
        var b = _world.As(_world.EmployeeB).Chats;
        Assert.Equal("Таємне", (await b.GetMessagesAsync(group, null, null, 50, Token)).Ok().Messages[^1].Text);
        (await a.SendAsync(group, Text("Знову разом"), Token)).Ok();
        Assert.Contains(_world.EmployeeB.Id, _world.ChatEvents.Added[^1].Recipients);
        Assert.Equal("Знову разом", Assert.Single((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items).Preview);
    }

    [Fact]
    public async Task A_member_without_the_right_to_chats_is_asked_for_no_signal_of_typing()
    {
        // Security test S7-03: the hub knew only that the person was a member, and their token still named the right.
        var a = _world.As(_world.EmployeeA).Chats;
        var group = (await a.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id, _world.EmployeeS.Id], Token)).Ok();
        var b = _world.As(_world.EmployeeB).Chats;
        Assert.Equal(3, (await b.GetMemberIdsAsync(group, Token))!.Count);

        await DenyChatsAsync(_world.EmployeeB.Id, denied: true);

        Assert.Null(await b.GetMemberIdsAsync(group, Token));
        Assert.Equal(new[] { _world.EmployeeA.Id, _world.EmployeeS.Id }.Order(), (await a.GetMemberIdsAsync(group, Token))!.Order());

        await DenyChatsAsync(_world.EmployeeB.Id, denied: false);
        Assert.Contains(_world.EmployeeB.Id, (await _world.As(_world.EmployeeB).Chats.GetMemberIdsAsync(group, Token))!);
    }

    [Fact]
    public async Task A_blocked_member_hears_nothing()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var group = (await a.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id, _world.EmployeeS.Id], Token)).Ok();
        _world.Master.Users.Single(u => u.Id == _world.EmployeeB.Id).SetActive(false);
        await _world.Master.SaveChangesAsync(Token);

        (await a.SendAsync(group, Text("Новина"), Token)).Ok();

        Assert.DoesNotContain(_world.EmployeeB.Id, _world.ChatEvents.Added[^1].Recipients);
    }

    [Fact]
    public async Task A_guest_hears_while_they_are_admitted_and_hold_the_right_where_they_work()
    {
        var guest = _world.AddPerson("guest@example.com", (_world.BProj, _world.Employee, true));

        // A colleague while the chat is opened: opening one with anybody else would admit them.
        _world.WorksElsewhere(guest, _world.A.Id);
        var chat = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(guest.Id, Token)).Ok();
        _world.Db.StaffPositions.RemoveRange(_world.PositionsOf(guest));
        await _world.Db.SaveChangesAsync(Token);

        // Only a former colleague by now: nobody let them in as a guest.
        Assert.DoesNotContain(guest.Id, await SendAsync(chat, guest.Id, Permissions.Chats.Use));

        _world.Master.Participations.Add(new Participation(guest.Id, _world.A.Id, DateTimeOffset.UtcNow, admitted: true));
        await _world.Master.SaveChangesAsync(Token);
        Assert.Contains(guest.Id, await SendAsync(chat, guest.Id, Permissions.Chats.Use));
        Assert.DoesNotContain(guest.Id, await SendAsync(chat, guest.Id, Permissions.Documents.View));
    }

    [Fact]
    public async Task A_platform_administrator_hears_of_their_chats()
    {
        var chat = (await _world.As(_world.Admin).Chats.OpenDirectAsync(_world.EmployeeA.Id, Token)).Ok();

        (await _world.As(_world.EmployeeA).Chats.SendAsync(chat, Text("Питання"), Token)).Ok();

        Assert.Contains(_world.Admin.Id, _world.ChatEvents.Added[^1].Recipients);
    }

    [Fact]
    public async Task The_audience_costs_the_same_reads_whatever_the_number_of_members()
    {
        var recorder = new SqlRecorder();
        await using var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>(_database.OrganizationOptions).AddInterceptors(recorder).Options);
        var a = _world.As(_world.EmployeeA).Chats;
        var small = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var people = Enumerable.Range(0, 20).Select(i => _world.AddPerson($"many{i}@example.com", (_world.AHr, _world.Employee, true)).Id).ToList();
        var large = (await a.CreateGroupAsync("Усі", people, Token)).Ok();
        var audience = _world.As(_world.EmployeeA, services => services.AddSingleton(db)).Get<ChatAudience>();

        await audience.GetAsync(small, Token);
        var few = recorder.Commands.Count;
        Assert.Equal(21, (await audience.GetAsync(large, Token)).Count);

        Assert.Equal(few, recorder.Commands.Count - few);
    }

    /// <summary>
    /// Builds a message with a new client identifier.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Text(string text) => new(Guid.NewGuid(), $"<p>{text}</p>", []);

    /// <summary>
    /// Sends a message of EmployeeA while a person holds a permission in another organization.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="person">The person.</param>
    /// <param name="permission">What they hold elsewhere.</param>
    /// <returns>Who was told.</returns>
    private async Task<IReadOnlyCollection<Guid>> SendAsync(Guid chat, Guid person, string permission)
    {
        var sender = _world.As(_world.EmployeeA, services => services.AddSingleton<IAccountPermissions>(new HeldElsewhere(person, permission)));

        // As every change of a permission does: what the person holds is remembered for a minute.
        sender.Get<AccessCache>().Changed();
        (await sender.Chats.SendAsync(chat, Text("Привіт"), Token)).Ok();
        return _world.ChatEvents.Added[^1].Recipients;
    }

    /// <summary>
    /// Takes the right to the chats from a person or gives it back.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="denied">Whether it is taken.</param>
    /// <returns>A task.</returns>
    private async Task DenyChatsAsync(Guid person, bool denied)
    {
        var member = await _world.Db.Members.Include(static m => m.PermissionOverrides).SingleAsync(m => m.Id == person, Token);
        member.SetPermissionOverrides([], denied ? [Permissions.Chats.Use] : []);
        await _world.Db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// One person holds one permission in an organization outside the tests' database.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="permission">The permission.</param>
    private sealed class HeldElsewhere(Guid person, string permission) : IAccountPermissions
    {
        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<string>>(userId == person ? new HashSet<string>(StringComparer.Ordinal) { permission } : []);
    }
}
