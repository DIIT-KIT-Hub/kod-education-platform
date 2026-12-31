using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Commands.DeleteSignerGroup;
using ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Domain;
using ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;
using ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.SignerGroups;

/// <summary>
/// Steps of a route addressed to a position or a group: whom they lead to, that one of them is enough, and what happens
/// when there is nobody; and the groups themselves.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class RouteAddressTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Any_one_of_a_group_is_enough_and_the_others_are_told()
    {
        var group = await GroupAsync("Бухгалтерія", World.SignerA, World.SignerA2);
        var id = await SendAsync(Stage(ToGroup(group)), RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Acknowledge)));
        var card = await GetAsync(World.SignerA, id);
        Assert.Equal("Бухгалтерія", Assert.Single(card.Stages[0].Addressees).Name);
        Assert.Equal(2, card.Stages[0].Participants.Count);

        Assert.True((await World.As(World.SignerA2).SendAsync(new ApproveDocumentCommand(id, card.SubmittedAt!.Value, null))).IsSuccess);

        var after = await GetAsync(World.AuthorA, id);
        Assert.True(after.Stages[1].IsCurrent);
        Assert.Equal(SignerStatus.Superseded, after.Participants().Single(p => p.UserId == World.SignerA.Id).Status);
        Assert.Contains((World.SignerA.Id, NotificationKind.DocumentTaskDone), Told());
        Assert.Equal(ErrorType.Conflict, (await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(id, card.SubmittedAt.Value, null))).Failure());
    }

    [Fact]
    public async Task A_position_leads_to_whoever_holds_it_when_the_stage_opens()
    {
        var id = await SendAsync(RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Approve)), Stage(ToPosition(World.World.A)));
        var sent = await GetAsync(World.AuthorA, id);
        Assert.Empty(sent.Stages[1].Participants);

        // The position changes hands before the route reaches it.
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA2.Id).SetPositions([(World.World.AHr.Id, World.Clerk.Id, (string?)null, true)]);
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA.Id).SetPositions([(World.World.A.Id, World.Clerk.Id, (string?)null, true)]);
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.True((await World.As(World.ReaderA).SendAsync(new ApproveDocumentCommand(id, sent.SubmittedAt!.Value, null))).IsSuccess);

        Assert.Equal(World.SignerA.Id, Assert.Single((await GetAsync(World.AuthorA, id)).Stages[1].Participants).UserId);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Failure());
    }

    [Fact]
    public async Task A_step_nobody_can_act_on_waits_and_goes_on_once_somebody_can()
    {
        var group = await GroupAsync("Каса", World.OutsiderA);
        var id = await SendAsync(Stage(ToGroup(group)), RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Approve)));

        var waiting = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.InSigning, waiting.Status);
        Assert.True(Assert.Single(waiting.Stages[0].Addressees).IsUnfilled);
        Assert.False(waiting.Stages[1].IsCurrent);
        Assert.Contains((World.AuthorA.Id, NotificationKind.DocumentStepUnfilled), Told());
        Assert.Contains((World.RegistrarA.Id, NotificationKind.DocumentStepUnfilled), Told());

        Assert.True((await World.As(World.RegistrarA).SendAsync(new UpdateSignerGroupCommand(group, "Каса", [World.SignerA.Id]))).IsSuccess);
        Assert.Equal(1, await World.As(World.RegistrarA).Get<RouteUpkeep>().RunAsync(TestContext.Current.CancellationToken));

        Assert.Equal(World.SignerA.Id, Assert.Single((await GetAsync(World.AuthorA, id)).Stages[0].Participants).UserId);
    }

    [Fact]
    public async Task Groups_are_kept_by_their_keepers_and_not_deleted_while_a_route_needs_them()
    {
        var group = await GroupAsync("Юристи", World.SignerA);
        var registrar = World.As(World.RegistrarA);

        Assert.Equal(ErrorType.Forbidden, (await World.As(World.AuthorA).SendAsync(new CreateSignerGroupCommand("Інша", [World.SignerA.Id]))).Failure());
        Assert.Equal(SignerGroupService.NameTakenCode, (await registrar.SendAsync(new CreateSignerGroupCommand("юристи", [World.SignerA.Id]))).Error!.Code);
        World.Db.DiscardChanges();
        Assert.Equal(ErrorType.Validation, (await registrar.SendAsync(new CreateSignerGroupCommand("Порожня", []))).Failure());
        Assert.Equal(ErrorType.Validation, (await registrar.SendAsync(new CreateSignerGroupCommand("Чужі", [Guid.NewGuid()]))).Failure());
        Assert.Equal(ErrorType.NotFound, (await registrar.SendAsync(new UpdateSignerGroupCommand(Guid.NewGuid(), "Нова", [World.SignerA.Id]))).Failure());

        await SendAsync(RouteOf.Stage((World.ReaderA.Id, ParticipantRole.Approve)), Stage(ToGroup(group)));
        Assert.Equal(DeleteSignerGroupHandler.InUseCode, (await registrar.SendAsync(new DeleteSignerGroupCommand(group))).Error!.Code);

        var free = await GroupAsync("Вільна", World.SignerA2);
        Assert.True((await registrar.SendAsync(new DeleteSignerGroupCommand(free))).IsSuccess);
        Assert.Equal("Юристи", Assert.Single(await registrar.SendAsync(new ListSignerGroupsQuery())).Name);
        Assert.Contains(AuditActions.SignerGroupDeleted, World.Audit.Actions());
    }

    [Fact]
    public async Task An_author_finds_groups_and_held_positions_and_cannot_address_what_is_gone()
    {
        await GroupAsync("Група закупівель", World.SignerA);
        var author = World.As(World.AuthorA);

        var groups = await author.SendAsync(new SearchRouteAddresseesQuery("закуп"));
        Assert.Equal(RouteSourceKind.Group, Assert.Single(groups).Kind);
        var positions = await author.SendAsync(new SearchRouteAddresseesQuery("clerk"));
        Assert.Contains(positions, p => p.Kind == RouteSourceKind.Position && p.SourceId == World.World.AHr.Id && p.RoleId == World.Clerk.Id);
        Assert.Empty(await author.SendAsync(new SearchRouteAddresseesQuery("c")));

        Assert.Equal(ErrorType.Validation, (await TryAsync(Stage(ToGroup(Guid.NewGuid())))).Failure());
    }

    [Fact]
    public async Task Groups_added_at_the_same_moment_never_pass_the_limit_together()
    {
        await FillAsync(Enumerable.Range(1, SignerGroup.MaxGroups - 1).Select(static i => new SignerGroup($"Група {i}")));

        var results = await SendAtOnceAsync(World.RegistrarA, i => new CreateSignerGroupCommand($"Нова група {i}", [World.SignerA.Id]));

        AssertOneFits(results, CreateSignerGroupHandler.LimitCode);
        Assert.Equal(SignerGroup.MaxGroups, await World.Db.Set<SignerGroup>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_change_of_the_people_alone_makes_an_open_form_outdated()
    {
        // Review R1-F04: the people are rows of their own, so the version of the group's row has to be moved for them.
        var group = await GroupAsync("Склад", World.SignerA);
        var registrar = World.As(World.RegistrarA);
        var opened = Assert.Single(await registrar.SendAsync(new ListSignerGroupsQuery())).Revision;

        Assert.True((await registrar.SendAsync(new UpdateSignerGroupCommand(group, "Склад", [World.SignerA2.Id], opened))).IsSuccess);
        var late = await registrar.SendAsync(new UpdateSignerGroupCommand(group, "Склад", [World.SignerA.Id], opened));

        Assert.Equal("concurrency", late.Error?.Code);
        Assert.Equal([World.SignerA2.Id], Assert.Single(await registrar.SendAsync(new ListSignerGroupsQuery())).Members.Select(static m => m.Id));
    }

    private static RouteStage Stage(RouteAddress address) => new([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, address)]);

    private static RouteAddress ToGroup(Guid id) => new(RouteSourceKind.Group, id, null, string.Empty);

    private RouteAddress ToPosition(OrganizationUnit unit) => new(RouteSourceKind.Position, unit.Id, World.Clerk.Id, string.Empty);

    private async Task<Guid> GroupAsync(string name, params User[] people)
        => (await World.As(World.RegistrarA).SendAsync(new CreateSignerGroupCommand(name, [.. people.Select(static p => p.Id)]))).Ok();

    private Task<Result<Guid>> TryAsync(params RouteStage[] stages)
        => World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()));

    private async Task<Guid> SendAsync(params RouteStage[] stages) => (await TryAsync(stages)).Ok();

    private List<(Guid UserId, NotificationKind Kind)> Told() => [.. World.NotificationEvents.Received.Select(static r => (r.UserId, r.Notification.Kind))];
}
