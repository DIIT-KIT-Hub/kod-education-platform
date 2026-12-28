using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.EventHandlers;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// Chats: one-to-one and group membership, numbering, resends, read positions, sanitizing and attachments.
/// </summary>
public sealed class ChatTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatTests"/> class on emptied PostgreSQL test databases (the in-memory
    /// provider ignores transactions, unique indexes and <c>xmin</c>, and runs queries PostgreSQL cannot translate).
    /// </summary>
    /// <param name="database">The test databases.</param>
    public ChatTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task There_is_one_direct_chat_per_pair_whoever_opens_it()
    {
        var first = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var again = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var other = (await _world.As(_world.EmployeeB).Chats.OpenDirectAsync(_world.EmployeeA.Id, CancellationToken.None)).Ok();

        Assert.Equal(first, again);
        Assert.Equal(first, other);
        Assert.Single(_world.Db.Chats);
        Assert.Equal(ErrorType.Validation, (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeA.Id, CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task The_members_of_a_chat_are_found_as_let_in_for_the_participations()
    {
        await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None);
        var evidence = _world.As(_world.EmployeeA).Get<IEnumerable<IParticipationEvidence>>().OfType<ChatParticipation>().Single();

        var found = await evidence.FindAsync([_world.EmployeeB.Id, _world.EmployeeS.Id], CancellationToken.None);

        Assert.Equal(new Dictionary<Guid, bool> { [_world.EmployeeB.Id] = true }, found);
    }

    [Fact]
    public async Task A_chat_does_not_exist_for_people_outside_it()
    {
        var chat = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var outsider = _world.As(_world.EmployeeS).Chats;

        Assert.Equal(ErrorType.NotFound, (await outsider.GetAsync(chat, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await outsider.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await outsider.SendAsync(chat, Text("Привіт"), CancellationToken.None)).Failure());
        Assert.Null(await outsider.GetMemberIdsAsync(chat, CancellationToken.None));
        Assert.Empty(await outsider.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Messages_are_numbered_in_order_and_a_resend_lands_once()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var first = Text("Перше");

        var sent = (await a.SendAsync(chat, first, CancellationToken.None)).Ok();
        var second = (await a.SendAsync(chat, Text("Друге"), CancellationToken.None)).Ok();
        var resent = (await a.SendAsync(chat, first, CancellationToken.None)).Ok();

        Assert.Equal(1, sent.Sequence);
        Assert.Equal(2, second.Sequence);
        Assert.Equal(sent.Id, resent.Id);
        Assert.Equal(2, _world.Db.ChatMessages.Count());

        // Both members' pages get each new message once.
        Assert.Equal(2, _world.ChatEvents.Added.Count);
        Assert.All(_world.ChatEvents.Added, static e => Assert.Equal(2, e.Recipients.Count));
    }

    [Fact]
    public async Task Unread_messages_count_from_the_read_position_which_only_moves_forward()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        await a.SendAsync(chat, Text("Раз"), CancellationToken.None);
        await a.SendAsync(chat, Text("Два"), CancellationToken.None);

        Assert.Equal(2, Assert.Single(await b.ListAsync(CancellationToken.None)).UnreadCount);
        Assert.Equal(0, Assert.Single(await a.ListAsync(CancellationToken.None)).UnreadCount);

        Assert.True((await b.MarkReadAsync(chat, 1, CancellationToken.None)).IsSuccess);
        Assert.True((await b.MarkReadAsync(chat, 0, CancellationToken.None)).IsSuccess);
        var summary = Assert.Single(await b.ListAsync(CancellationToken.None));
        Assert.Equal(1, summary.UnreadCount);
        Assert.Equal(1, summary.LastReadSequence);

        // A position beyond the newest message stops at it.
        await b.MarkReadAsync(chat, 99, CancellationToken.None);
        Assert.Equal(2, Assert.Single(await b.ListAsync(CancellationToken.None)).LastReadSequence);
    }

    [Fact]
    public async Task Only_text_formatting_survives_in_a_message()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();

        var message = (await a.SendAsync(
            chat,
            Text("<p><strong>Жирний</strong> <a href=\"https://example.com\" onclick=\"x()\">лінк</a><script>alert(1)</script><img src=\"/media/x\"></p><ul><li>пункт</li></ul>"),
            CancellationToken.None)).Ok();

        Assert.Contains("<strong>Жирний</strong>", message.Body, StringComparison.Ordinal);
        Assert.Contains("rel=\"noopener noreferrer nofollow\"", message.Body, StringComparison.Ordinal);
        Assert.Contains("<li>пункт</li>", message.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("script", message.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", message.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", message.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Жирний лінк\nпункт", message.Text);

        Assert.Equal(ErrorType.Validation, (await a.SendAsync(chat, Text("<p> </p>"), CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task Anyone_leaves_a_group_but_only_its_owner_removes_others()
    {
        var owner = _world.As(_world.EmployeeA).Chats;
        var chat = (await owner.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();

        Assert.Equal(ErrorType.Validation, (await _world.As(_world.EmployeeB).Chats.RemoveMemberAsync(chat, _world.EmployeeS.Id, CancellationToken.None)).Failure());
        Assert.True((await _world.As(_world.EmployeeS).Chats.RemoveMemberAsync(chat, _world.EmployeeS.Id, CancellationToken.None)).IsSuccess);
        Assert.True((await owner.RemoveMemberAsync(chat, _world.EmployeeB.Id, CancellationToken.None)).IsSuccess);

        var details = (await owner.GetAsync(chat, CancellationToken.None)).Ok();
        Assert.Equal(_world.EmployeeA.Id, Assert.Single(details.Members).User.Id);
        Assert.Contains(_world.ChatEvents.Removed, e => e.Recipients.Contains(_world.EmployeeS.Id));
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).Chats.GetAsync(chat, CancellationToken.None)).Failure());

        // Created, left, removed: the chat tells its story.
        var notes = (await owner.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages;
        Assert.Equal([ChatEvent.Created, ChatEvent.MemberLeft, ChatEvent.MemberRemoved], notes.Select(static m => m.Event!.Value));

        // The last member leaving deletes the chat.
        Assert.True((await owner.RemoveMemberAsync(chat, _world.EmployeeA.Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(_world.Db.Chats);
    }

    [Fact]
    public async Task A_person_who_leaves_the_organization_leaves_its_group_chats()
    {
        var leaving = _world.AddPerson("leaving@example.com", (_world.AHr, _world.Employee, true));
        _world.WorksElsewhere(leaving, _world.A.Id);
        var owner = _world.As(_world.EmployeeA).Chats;
        var group = (await owner.CreateGroupAsync("Проєкт", [leaving.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var alone = (await _world.As(leaving).Chats.CreateGroupAsync("Нотатки", [_world.EmployeeS.Id], CancellationToken.None)).Ok();
        Assert.True((await _world.As(_world.EmployeeS).Chats.RemoveMemberAsync(alone, _world.EmployeeS.Id, CancellationToken.None)).IsSuccess);

        // A platform administrator takes the last position in A away.
        var removed = await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(leaving.Id, new UserFormDto(leaving.Email!, leaving.LastName, leaving.FirstName, leaving.MiddleName, leaving.PhoneNumber, [], [], [])));

        Assert.True(removed.IsSuccess);
        Assert.DoesNotContain(_world.Master.Memberships, m => m.UserId == leaving.Id && m.OrganizationId == _world.A.Id);
        var details = (await owner.GetAsync(group, CancellationToken.None)).Ok();
        Assert.DoesNotContain(details.Members, m => m.User.Id == leaving.Id);
        Assert.Equal(2, details.Members.Count);
        Assert.DoesNotContain(_world.Db.Chats, c => c.Id == alone);
    }

    [Fact]
    public async Task A_person_who_leaves_the_organization_loses_its_direct_chats_which_stay_history_for_the_other()
    {
        var leaving = _world.AddPerson("leaving.direct@example.com", (_world.AHr, _world.Employee, true));
        _world.WorksElsewhere(leaving, _world.A.Id);
        var colleague = _world.As(_world.EmployeeA).Chats;
        var chat = (await colleague.OpenDirectAsync(leaving.Id, CancellationToken.None)).Ok();
        (await colleague.SendAsync(chat, Text("Привіт"), CancellationToken.None)).Ok();
        (await _world.As(leaving).Chats.SendAsync(chat, Text("Вітаю"), CancellationToken.None)).Ok();

        var removed = await _world.As(_world.Admin).SendAsync(new UpdateUserCommand(leaving.Id, new UserFormDto(leaving.Email!, leaving.LastName, leaving.FirstName, leaving.MiddleName, leaving.PhoneNumber, [], [], [])));
        Assert.True(removed.IsSuccess);

        // The colleague keeps the conversation and sees the other person as gone; nothing more can be sent there, and
        // nothing reaches the person who left.
        var details = (await colleague.GetAsync(chat, CancellationToken.None)).Ok();
        Assert.True(Assert.Single(details.Members, m => m.User.Id == leaving.Id).HasLeft);
        Assert.Contains(await colleague.ListAsync(CancellationToken.None), c => c.Id == chat);
        Assert.Equal(2, (await colleague.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages.Count);
        Assert.Equal([_world.EmployeeA.Id], await colleague.GetMemberIdsAsync(chat, CancellationToken.None));
        Assert.Equal(ErrorType.Validation, (await colleague.SendAsync(chat, Text("Ви тут?"), CancellationToken.None)).Failure());

        // The person who left reads nothing of it, even with the permission to chat, and does not open it again alone.
        var gone = _world.As(leaving, ["chats.use"]).Chats;
        Assert.Equal(ErrorType.NotFound, (await gone.GetAsync(chat, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await gone.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Failure());
        Assert.DoesNotContain(await gone.ListAsync(CancellationToken.None), c => c.Id == chat);
        Assert.False((await gone.OpenDirectAsync(_world.EmployeeA.Id, CancellationToken.None)).IsSuccess);
        Assert.Contains(_world.ChatEvents.Removed, e => e.ChatId == chat && e.Recipients.Contains(leaving.Id));
    }

    [Fact]
    public async Task A_departure_announced_late_leaves_alone_the_chats_joined_after_it()
    {
        // Review R2-Q04: the outbox delivers the departure after the person was let into chats again as a guest; only
        // what they joined before the moment they left goes.
        var person = _world.AddPerson("late.departure@example.com", (_world.AHr, _world.Employee, true));
        var colleague = _world.As(_world.EmployeeA).Chats;
        var before = (await colleague.CreateGroupAsync("До звільнення", [person.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var directBefore = (await colleague.OpenDirectAsync(person.Id, CancellationToken.None)).Ok();
        var departure = DateTimeOffset.UtcNow;
        _world.Db.Members.Single(m => m.Id == person.Id).Leave(departure);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The database keeps microseconds: what follows must come visibly after the departure.
        while (DateTimeOffset.UtcNow <= departure.AddMilliseconds(2))
        {
            await Task.Yield();
        }

        var after = (await colleague.CreateGroupAsync("Після звільнення", [person.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var directAfter = (await _world.As(_world.EmployeeS).Chats.OpenDirectAsync(person.Id, CancellationToken.None)).Ok();

        // The person holds no position here when the departure arrives (else they came back: the next test).
        var positions = _world.Db.StaffPositions.Where(p => p.UserId == person.Id).ToList();
        _world.Db.StaffPositions.RemoveRange(positions);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reaction = _world.As(_world.Admin).Get<IEnumerable<IDomainEventHandler<LeftOrganization>>>().OfType<ChatOffboarding>().Single();
        await reaction.HandleAsync(new LeftOrganization(person.Id), TestContext.Current.CancellationToken);

        Assert.DoesNotContain((await colleague.GetAsync(before, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id);
        Assert.Contains((await colleague.GetAsync(after, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id);
        Assert.True(Assert.Single((await colleague.GetAsync(directBefore, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id).HasLeft);
        Assert.False(Assert.Single((await _world.As(_world.EmployeeS).Chats.GetAsync(directAfter, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id).HasLeft);

        // A conversation a member opened again after the departure counts from then on: a second delivery keeps it (the
        // person, hired for a while to be found again, has no position here again when it arrives).
        _world.Db.StaffPositions.AddRange(positions);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.True((await colleague.OpenDirectAsync(person.Id, CancellationToken.None)).IsSuccess);
        _world.Db.StaffPositions.RemoveRange(positions);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await reaction.HandleAsync(new LeftOrganization(person.Id), TestContext.Current.CancellationToken);
        Assert.False(Assert.Single((await colleague.GetAsync(directBefore, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id).HasLeft);
        Assert.Contains((await colleague.GetAsync(after, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id);
    }

    [Fact]
    public async Task A_departure_delivered_after_the_person_came_back_takes_no_chat_away()
    {
        // Review R2-Q04: hired again before the outbox delivered the departure, the person keeps every chat, those from
        // before the departure too (the recorded moment of leaving stays, so only the position tells the return).
        var person = _world.AddPerson("came.back@example.com", (_world.AHr, _world.Employee, true));
        var colleague = _world.As(_world.EmployeeA).Chats;
        var group = (await colleague.CreateGroupAsync("Команда", [person.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var direct = (await colleague.OpenDirectAsync(person.Id, CancellationToken.None)).Ok();
        _world.Db.Members.Single(m => m.Id == person.Id).Leave(DateTimeOffset.UtcNow);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reaction = _world.As(_world.Admin).Get<IEnumerable<IDomainEventHandler<LeftOrganization>>>().OfType<ChatOffboarding>().Single();
        await reaction.HandleAsync(new LeftOrganization(person.Id), TestContext.Current.CancellationToken);

        Assert.Contains((await colleague.GetAsync(group, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id);
        Assert.False(Assert.Single((await colleague.GetAsync(direct, CancellationToken.None)).Ok().Members, m => m.User.Id == person.Id).HasLeft);
    }

    [Fact]
    public async Task People_without_chats_cannot_be_found_or_added()
    {
        var a = _world.As(_world.EmployeeA).Chats;

        var found = await a.SearchPeopleAsync("steward", CancellationToken.None);
        Assert.Empty(found);
        Assert.Contains(await a.SearchPeopleAsync("employee", CancellationToken.None), p => p.Id == _world.EmployeeB.Id);
        Assert.DoesNotContain(await a.SearchPeopleAsync("employee", CancellationToken.None), p => p.Id == _world.EmployeeA.Id);
        Assert.Equal(ErrorType.Validation, (await a.OpenDirectAsync(_world.StewardA.Id, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await a.CreateGroupAsync(null, [_world.EmployeeB.Id, _world.StewardA.Id], CancellationToken.None)).Failure());

        // A person without the permission does not use chats at all.
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.StewardA).Chats.OpenDirectAsync(_world.EmployeeA.Id, CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task A_guest_finds_only_the_people_of_their_chats_or_one_person_by_the_whole_address()
    {
        // Review R2-T03: a guest admitted for one chat must not walk the organization's directory.
        var partner = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.Shared.Id, CancellationToken.None)).Ok();
        Assert.NotEqual(Guid.Empty, partner);
        var world = _world;
        var guest = _world.As(_world.Shared, services =>
        {
            var organization = new OrganizationContext();
            organization.Enter(new Organization(world.A.Id, world.A.Code, world.A.Name, "odc_tests_org_a"), OrganizationAccess.Guest);
            services.AddSingleton(organization);
        }).Chats;

        var byPart = await guest.SearchPeopleAsync("example", CancellationToken.None);
        Assert.Equal([_world.EmployeeA.Id], byPart.Select(static p => p.Id));
        Assert.Empty(await guest.SearchPeopleAsync("hr.a", CancellationToken.None));
        Assert.Equal([_world.HrA.Id], (await guest.SearchPeopleAsync(" hr.a@example.com ", CancellationToken.None)).Select(static p => p.Id));

        // A member of the organization still finds its people by any part.
        Assert.Contains(await _world.As(_world.EmployeeA).Chats.SearchPeopleAsync("hr.a", CancellationToken.None), p => p.Id == _world.HrA.Id);
    }

    [Fact]
    public async Task A_guest_adds_nobody_to_a_group_and_a_member_does()
    {
        // Review TEN-N3: a guest named the organization's own people by their identifiers and brought them in.
        var member = _world.As(_world.EmployeeA).Chats;
        var group = (await member.CreateGroupAsync("Проєкт", [_world.Shared.Id], CancellationToken.None)).Ok();
        var others = (await member.CreateGroupAsync("Без гостя", [_world.EmployeeS.Id], CancellationToken.None)).Ok();
        var world = _world;
        var guest = _world.As(_world.Shared, services =>
        {
            var organization = new OrganizationContext();
            organization.Enter(new Organization(world.A.Id, world.A.Code, world.A.Name, "odc_tests_org_a"), OrganizationAccess.Guest);
            services.AddSingleton(organization);
        }).Chats;

        var refused = await guest.AddMembersAsync(group, [_world.HrA.Id], CancellationToken.None);

        Assert.Equal(ErrorType.Validation, refused.Failure());
        Assert.StartsWith("Гість організації не може додавати людей", refused.Error?.Message, StringComparison.Ordinal);
        Assert.False(await _world.Db.ChatMembers.AnyAsync(m => m.ChatId == group && m.UserId == _world.HrA.Id, TestContext.Current.CancellationToken));

        // Nor does a guest bring them together in a new group.
        var group2 = await guest.CreateGroupAsync("Група гостя", [_world.HrA.Id], CancellationToken.None);
        Assert.Equal(ErrorType.Validation, group2.Failure());
        Assert.StartsWith("Гість організації не може створювати групові чати", group2.Error?.Message, StringComparison.Ordinal);
        Assert.False(await _world.Db.Chats.AnyAsync(c => c.Title == "Група гостя", TestContext.Current.CancellationToken));

        // A chat the guest is not in stays unknown to them.
        Assert.Equal(ErrorType.NotFound, (await guest.AddMembersAsync(others, [_world.HrA.Id], CancellationToken.None)).Failure());

        Assert.True((await member.AddMembersAsync(group, [_world.HrA.Id], CancellationToken.None)).IsSuccess);
        Assert.True(await _world.Db.ChatMembers.AnyAsync(m => m.ChatId == group && m.UserId == _world.HrA.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_guest_writes_only_to_a_person_they_share_a_chat_with_or_name_by_the_whole_address()
    {
        // Security test S7-01: a guest opened a chat with any employee whose identifier they had.
        var member = _world.As(_world.EmployeeA).Chats;
        (await member.CreateGroupAsync("Проєкт", [_world.Shared.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var world = _world;
        var guest = _world.As(_world.Shared, services =>
        {
            var organization = new OrganizationContext();
            organization.Enter(new Organization(world.A.Id, world.A.Code, world.A.Name, "odc_tests_org_a"), OrganizationAccess.Guest);
            services.AddSingleton(organization);
        }).Chats;

        // An employee they share nothing with, one who does not use the chats and nobody at all: one answer.
        var answers = new List<(ErrorType? Type, string? Message)>();
        foreach (var person in new[] { _world.HrA.Id, _world.StewardA.Id, Guid.NewGuid() })
        {
            var refused = await guest.OpenDirectAsync(person, CancellationToken.None);
            answers.Add((refused.Failure(), refused.Error?.Message));
        }

        // Nor does a part of the address, another person's address or the address of somebody without the chats name them.
        foreach (var (person, address) in new[]
        {
            (_world.HrA.Id, _world.HrA.Email![..^1]),
            (_world.HrA.Id, _world.EmployeeS.Email!),
            (_world.StewardA.Id, _world.StewardA.Email!),
            (Guid.NewGuid(), _world.HrA.Email),
        })
        {
            var refused = await guest.OpenDirectAsync(person, CancellationToken.None, address);
            answers.Add((refused.Failure(), refused.Error?.Message));
        }

        Assert.Equal(ErrorType.Validation, Assert.Single(answers.Distinct()).Type);
        Assert.Single(await _world.Db.Chats.ToListAsync(TestContext.Current.CancellationToken));

        // The whole address, in any spelling an account is found by, is what the picker asks of a guest too.
        var named = (await guest.OpenDirectAsync(_world.Admin.Id, CancellationToken.None, $" {_world.Admin.Email!.ToUpperInvariant()} ")).Ok();
        Assert.Equal(named, (await guest.OpenDirectAsync(_world.Admin.Id, CancellationToken.None)).Ok());

        // The people of their group are met already, and a chat that exists opens again.
        var chat = (await guest.OpenDirectAsync(_world.EmployeeS.Id, CancellationToken.None)).Ok();
        Assert.Equal(chat, (await guest.OpenDirectAsync(_world.EmployeeS.Id, CancellationToken.None)).Ok());
        var begun = (await _world.As(_world.HrA).Chats.OpenDirectAsync(_world.Shared.Id, CancellationToken.None)).Ok();
        Assert.Equal(begun, (await guest.OpenDirectAsync(_world.HrA.Id, CancellationToken.None)).Ok());
    }

    [Fact]
    public async Task The_address_of_a_guest_is_neither_shown_nor_found_by_its_parts()
    {
        // Audit finding OBJ-06: the people of another organization tell their addresses themselves.
        var guest = _world.AddPerson("guest.person@example.com");
        _world.WorksElsewhere(guest, _world.B.Id);
        _world.Master.Participations.Add(new Participation(guest.Id, _world.A.Id, DateTimeOffset.UtcNow, admitted: true));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var chats = _world.As(_world.EmployeeA).Chats;

        Assert.DoesNotContain(await chats.SearchPeopleAsync("guest.person@exam", CancellationToken.None), p => p.Id == guest.Id);
        Assert.All((await chats.SearchPeopleAsync(guest.Email, CancellationToken.None)).Where(p => p.Id == guest.Id), static p => Assert.Empty(p.Email));
        Assert.Contains(await chats.SearchPeopleAsync("hr.a@exam", CancellationToken.None), p => p.Id == _world.HrA.Id && p.Email == _world.HrA.Email);
    }

    [Fact]
    public async Task A_person_is_found_by_the_whole_address_as_it_is_written_whatever_its_script()
    {
        // Review R1-Z04: the members keep the ASCII form of a domain, so the address people know found nobody.
        await _world.Db.Members.Where(m => m.Id == _world.HrA.Id)
            .ExecuteUpdateAsync(static set => set.SetProperty(static m => m.Email, "hr.a@xn--80a1acn3a.xn--j1amh"), CancellationToken.None);

        var found = await _world.As(_world.EmployeeA).Chats.SearchPeopleAsync("HR.A@Пошта.укр", CancellationToken.None);

        Assert.Equal([_world.HrA.Id], found.Select(static p => p.Id));
    }

    [Fact]
    public async Task Photos_and_allowed_files_are_attached_and_served_only_to_members()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();

        var message = (await a.SendAsync(chat, Text(string.Empty, File("фото.png"), File("звіт.pdf")), CancellationToken.None)).Ok();
        Assert.Equal([ChatAttachmentKind.Image, ChatAttachmentKind.File], message.Attachments.Select(static f => f.Kind));
        Assert.NotNull(message.Attachments[0].ThumbnailUrl);
        Assert.Null(message.Attachments[1].ThumbnailUrl);

        var photo = message.Attachments[0].Id;
        Assert.True((await _world.As(_world.EmployeeB).Chats.OpenAttachmentAsync(chat, photo, thumbnail: true, CancellationToken.None)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeS).Chats.OpenAttachmentAsync(chat, photo, thumbnail: false, CancellationToken.None)).Failure());

        // Executables and pages are refused; nothing of a refused message stays in the storage.
        var stored = _world.Files.Stored.Count;
        Assert.Equal(ErrorType.Validation, (await a.SendAsync(chat, Text("Ось", File("ok.pdf"), File("setup.exe")), CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await a.SendAsync(chat, Text("Ось", File("page.html")), CancellationToken.None)).Failure());
        Assert.Equal(stored, _world.Files.Stored.Count);

        // Deleting the message deletes its files.
        Assert.True((await a.DeleteAsync(chat, message.Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(_world.Files.Stored);
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeB).Chats.DeleteAsync(chat, message.Id, CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task Forwarded_messages_name_the_original_author_and_keep_their_files()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var s = _world.As(_world.EmployeeS).Chats;
        var direct = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var original = (await a.SendAsync(direct, Text("<p>Звіт</p>", File("фото.png")), CancellationToken.None)).Ok();
        var group = (await b.CreateGroupAsync("Проєкт", [_world.EmployeeS.Id], CancellationToken.None)).Ok();

        var forwarded = Assert.Single((await b.ForwardAsync(group, direct, [original.Id], CancellationToken.None)).Ok());
        Assert.Equal(_world.EmployeeB.Id, forwarded.Author.Id);
        Assert.Equal(_world.EmployeeA.Id, forwarded.ForwardedFrom?.Id);
        Assert.Equal("Звіт", forwarded.Text);
        var copy = Assert.Single(forwarded.Attachments);
        Assert.NotNull(copy.ThumbnailUrl);

        // The group shares the stored file and its thumbnail (audit RATE-01): they stay when the original is deleted.
        Assert.Equal(2, _world.Files.Stored.Count);
        Assert.True((await a.DeleteAsync(direct, original.Id, CancellationToken.None)).IsSuccess);
        Assert.True((await s.OpenAttachmentAsync(group, copy.Id, thumbnail: true, CancellationToken.None)).IsSuccess);
        Assert.Equal(2, _world.Files.Stored.Count);

        // Forwarded again, it still names the first author; a forwarded message cannot be edited.
        var again = Assert.Single((await s.ForwardAsync(group, group, [forwarded.Id], CancellationToken.None)).Ok());
        Assert.Equal(_world.EmployeeA.Id, again.ForwardedFrom?.Id);
        Assert.Equal(ErrorType.Validation, (await s.EditAsync(group, again.Id, "<p>Інше</p>", CancellationToken.None)).Failure());

        // Only from the user's own chats, and only messages they still see.
        Assert.Equal(ErrorType.NotFound, (await s.ForwardAsync(group, direct, [original.Id], CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await b.ForwardAsync(group, direct, [original.Id], CancellationToken.None)).Failure());
        var note = (await b.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().Messages[0];
        Assert.Equal(ErrorType.Validation, (await b.ForwardAsync(direct, group, [note.Id], CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task Messages_are_paged_backwards_and_caught_up_forwards()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        for (var i = 1; i <= 5; i++)
        {
            await a.SendAsync(chat, Text($"Повідомлення {i}"), CancellationToken.None);
        }

        var newest = (await a.GetMessagesAsync(chat, null, null, 2, CancellationToken.None)).Ok();
        var older = (await a.GetMessagesAsync(chat, 4, null, 2, CancellationToken.None)).Ok();
        var missed = (await a.GetMessagesAsync(chat, null, 3, 10, CancellationToken.None)).Ok();

        Assert.Equal([4L, 5L], newest.Messages.Select(static m => m.Sequence));
        Assert.True(newest.HasMore);
        Assert.Equal([2L, 3L], older.Messages.Select(static m => m.Sequence));
        Assert.Equal([4L, 5L], missed.Messages.Select(static m => m.Sequence));
        Assert.False(missed.HasMore);
        Assert.Equal(5, missed.LastSequence);
    }

    [Fact]
    public async Task A_direct_chat_deleted_for_me_leaves_only_my_list_until_a_new_message()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        await a.SendAsync(chat, Text("Раз"), CancellationToken.None);
        await a.SendAsync(chat, Text("Два"), CancellationToken.None);

        Assert.True((await b.ClearHistoryAsync(chat, CancellationToken.None)).IsSuccess);

        Assert.Empty(await b.ListAsync(CancellationToken.None));
        Assert.Empty((await b.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages);
        Assert.Equal(2, (await a.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages.Count);
        Assert.Contains(_world.ChatEvents.Cleared, e => e.ChatId == chat && e.Recipients.SequenceEqual([_world.EmployeeB.Id]));

        // A new message brings the chat back with only what came after the clearing.
        await a.SendAsync(chat, Text("Три"), CancellationToken.None);
        var listed = Assert.Single(await b.ListAsync(CancellationToken.None));
        Assert.Equal("Три", listed.LastMessage?.Text);
        Assert.Equal(1, listed.UnreadCount);
        Assert.Equal([3L], (await b.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages.Select(static m => m.Sequence));
    }

    [Fact]
    public async Task Either_person_deletes_a_direct_chat_for_both_but_only_the_owner_deletes_a_group()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var direct = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        await a.SendAsync(direct, Text("Привіт"), CancellationToken.None);

        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeS).Chats.DeleteChatAsync(direct, CancellationToken.None)).Failure());
        Assert.True((await b.DeleteChatAsync(direct, CancellationToken.None)).IsSuccess);
        Assert.Empty(_world.Db.Chats);
        var removed = Assert.Single(_world.ChatEvents.Removed);
        Assert.Equal(new[] { _world.EmployeeA.Id, _world.EmployeeB.Id }.Order(), removed.Recipients.Order());

        var group = (await a.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        Assert.Equal(ErrorType.Forbidden, (await b.DeleteChatAsync(group, CancellationToken.None)).Failure());
        Assert.True((await a.DeleteChatAsync(group, CancellationToken.None)).IsSuccess);
        Assert.Empty(_world.Db.Chats);
    }

    [Fact]
    public async Task A_message_deleted_for_me_becomes_an_empty_placeholder_only_for_me()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var secret = (await a.SendAsync(chat, Text("Секрет"), CancellationToken.None)).Ok();
        var last = (await a.SendAsync(chat, Text("Останнє"), CancellationToken.None)).Ok();

        var placeholder = (await b.HideAsync(chat, secret.Id, CancellationToken.None)).Ok();
        Assert.True(placeholder.IsHidden);
        Assert.Empty(placeholder.Text);
        Assert.True((await b.HideAsync(chat, secret.Id, CancellationToken.None)).IsSuccess);

        // The numbering keeps no gaps for the reader; the author still sees the text.
        var mine = (await b.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages;
        Assert.Equal([1L, 2L], mine.Select(static m => m.Sequence));
        Assert.Equal([true, false], mine.Select(static m => m.IsHidden));
        Assert.Equal("Секрет", (await a.GetMessagesAsync(chat, null, null, 50, CancellationToken.None)).Ok().Messages[0].Text);
        Assert.Equal(1, Assert.Single(await b.ListAsync(CancellationToken.None)).UnreadCount);

        // Hiding the newest message shows the one before it in the list.
        await b.HideAsync(chat, last.Id, CancellationToken.None);
        Assert.Null(Assert.Single(await b.ListAsync(CancellationToken.None)).LastMessage);
        Assert.Equal("Останнє", Assert.Single(await a.ListAsync(CancellationToken.None)).LastMessage?.Text);

        // System notes cannot be hidden.
        var group = (await a.CreateGroupAsync(null, [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        var note = (await b.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().Messages[0];
        Assert.Equal(ErrorType.Validation, (await b.HideAsync(group, note.Id, CancellationToken.None)).Failure());
    }

    [Fact]
    public async Task A_reaction_is_set_changed_and_taken_back_by_the_same_kind()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var b = _world.As(_world.EmployeeB).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var message = (await a.SendAsync(chat, Text("Привіт"), CancellationToken.None)).Ok();

        var liked = (await b.ReactAsync(chat, message.Id, ReactionKind.Like, CancellationToken.None)).Ok();
        var like = Assert.Single(liked.Reactions);
        Assert.Equal(ReactionKind.Like, like.Kind);
        Assert.Equal([_world.EmployeeB.Id], like.UserIds);

        var both = (await a.ReactAsync(chat, message.Id, ReactionKind.Like, CancellationToken.None)).Ok();
        Assert.Equal(2, Assert.Single(both.Reactions).UserIds.Count);

        // Another kind replaces the person's reaction; the same kind again takes it back.
        var changed = (await b.ReactAsync(chat, message.Id, ReactionKind.Love, CancellationToken.None)).Ok();
        Assert.Equal([_world.EmployeeA.Id], Assert.Single(changed.Reactions, static r => r.Kind == ReactionKind.Like).UserIds);
        Assert.Equal([_world.EmployeeB.Id], Assert.Single(changed.Reactions, static r => r.Kind == ReactionKind.Love).UserIds);
        var back = (await b.ReactAsync(chat, message.Id, ReactionKind.Love, CancellationToken.None)).Ok();
        Assert.Equal(ReactionKind.Like, Assert.Single(back.Reactions).Kind);
        Assert.Single(_world.Db.ChatReactions);
    }

    [Fact]
    public async Task Only_members_react_and_only_to_a_text_that_is_still_there()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var message = (await a.SendAsync(chat, Text("Привіт"), CancellationToken.None)).Ok();
        var deleted = (await a.SendAsync(chat, Text("Помилка"), CancellationToken.None)).Ok();
        Assert.True((await a.DeleteAsync(chat, deleted.Id, CancellationToken.None)).IsSuccess);
        var group = (await a.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        var note = (await a.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().Messages[0];

        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeS).Chats.ReactAsync(chat, message.Id, ReactionKind.Like, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await a.ReactAsync(chat, message.Id, (ReactionKind)99, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await a.ReactAsync(chat, deleted.Id, ReactionKind.Like, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await a.ReactAsync(group, note.Id, ReactionKind.Like, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await a.ReactAsync(group, message.Id, ReactionKind.Like, CancellationToken.None)).Failure());
        Assert.Empty(_world.Db.ChatReactions);
    }

    [Fact]
    public async Task Any_member_adds_people_to_a_group_and_the_chat_notes_who_came()
    {
        var owner = _world.As(_world.EmployeeA).Chats;
        var group = (await owner.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        var before = (await owner.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().LastSequence;

        // Adding people who are already there changes nothing and writes no note.
        Assert.True((await owner.AddMembersAsync(group, [_world.EmployeeB.Id], CancellationToken.None)).IsSuccess);
        Assert.Equal(before, (await owner.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().LastSequence);

        // Nobody adds themselves to a chat they are not in.
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeS).Chats.AddMembersAsync(group, [_world.EmployeeS.Id], CancellationToken.None)).Failure());

        Assert.True((await _world.As(_world.EmployeeB).Chats.AddMembersAsync(group, [_world.EmployeeS.Id, _world.EmployeeS.Id], CancellationToken.None)).IsSuccess);

        var page = (await owner.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok();
        var note = page.Messages[^1];
        Assert.Equal((before + 1, ChatMessageKind.System, (ChatEvent?)ChatEvent.MembersAdded, _world.EmployeeB.Id), (note.Sequence, note.Kind, note.Event, note.Author.Id));
        Assert.Contains(_world.EmployeeS.LastName, note.Text, StringComparison.Ordinal);
        Assert.Equal(3, (await owner.GetAsync(group, CancellationToken.None)).Ok().Members.Count);
        var joined = Assert.Single(await _world.As(_world.EmployeeS).Chats.ListAsync(CancellationToken.None));
        Assert.Equal((group, 0), (joined.Id, joined.UnreadCount));
        Assert.Contains(_world.ChatEvents.Added, e => e.Recipients.Contains(_world.EmployeeS.Id));
    }

    [Fact]
    public async Task People_who_cannot_chat_too_many_people_or_a_direct_chat_are_refused()
    {
        var owner = _world.As(_world.EmployeeA).Chats;
        var group = (await owner.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        var direct = (await owner.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var crowd = Enumerable.Range(0, Chat.MaxMembers + 1).Select(static _ => Guid.CreateVersion7()).ToList();

        Assert.Equal(ErrorType.Validation, (await owner.AddMembersAsync(group, [_world.StewardA.Id], CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await owner.AddMembersAsync(group, [Guid.CreateVersion7()], CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await owner.AddMembersAsync(group, crowd, CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await owner.AddMembersAsync(direct, [_world.EmployeeS.Id], CancellationToken.None)).Failure());
        Assert.Equal(2, (await owner.GetAsync(group, CancellationToken.None)).Ok().Members.Count);
        Assert.Equal(2, (await owner.GetAsync(direct, CancellationToken.None)).Ok().Members.Count);
    }

    [Fact]
    public async Task A_group_is_renamed_by_any_member_with_a_note_and_a_direct_chat_keeps_no_title()
    {
        var owner = _world.As(_world.EmployeeA).Chats;
        var group = (await owner.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id], CancellationToken.None)).Ok();
        var direct = (await owner.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();

        Assert.True((await _world.As(_world.EmployeeB).Chats.RenameAsync(group, "  Звіт  ", CancellationToken.None)).IsSuccess);

        Assert.Equal("Звіт", (await owner.GetAsync(group, CancellationToken.None)).Ok().Title);
        var note = (await owner.GetMessagesAsync(group, null, null, 50, CancellationToken.None)).Ok().Messages[^1];
        Assert.Equal(((ChatEvent?)ChatEvent.Renamed, "Звіт"), (note.Event, note.Text));
        Assert.Equal(ErrorType.Validation, (await owner.RenameAsync(group, new string('а', Chat.TitleMaxLength + 1), CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await owner.RenameAsync(direct, "Ми", CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeS).Chats.RenameAsync(group, "Чуже", CancellationToken.None)).Failure());
        Assert.Equal("Звіт", (await owner.GetAsync(group, CancellationToken.None)).Ok().Title);
    }

    [Fact]
    public async Task Only_the_author_edits_a_message_and_the_edit_is_sanitized()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var message = (await a.SendAsync(chat, Text("<p>Було</p>"), CancellationToken.None)).Ok();

        var edited = (await a.EditAsync(chat, message.Id, "<p><b>Стало</b><script>alert(1)</script></p>", CancellationToken.None)).Ok();

        Assert.Equal(("Стало", true), (edited.Text, edited.EditedAt is not null));
        Assert.DoesNotContain("script", edited.Body, StringComparison.Ordinal);
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeB).Chats.EditAsync(chat, message.Id, "<p>Чуже</p>", CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await a.EditAsync(chat, message.Id, "<p> </p>", CancellationToken.None)).Failure());
        Assert.Equal(ErrorType.Validation, (await a.EditAsync(chat, message.Id, null, CancellationToken.None)).Failure());
        Assert.Equal("Стало", _world.Db.ChatMessages.Single(m => m.Id == message.Id).Text);
    }

    /// <summary>
    /// Builds a message with a new client identifier.
    /// </summary>
    /// <param name="body">The HTML.</param>
    /// <param name="files">The attachments.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Text(string body, params FileUpload[] files) => new(Guid.NewGuid(), body, files);

    /// <summary>
    /// Builds an uploaded file of a few bytes that start like its type (the server checks the content against the name).
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The upload.</returns>
    private static FileUpload File(string name)
    {
        byte[] content = Path.GetExtension(name) switch
        {
            ".pdf" => [.. "%PDF-1.4 "u8],
            ".png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            _ => [1, 2, 3, 4],
        };

        return new(new MemoryStream(content), name, "application/octet-stream", content.Length);
    }
}
