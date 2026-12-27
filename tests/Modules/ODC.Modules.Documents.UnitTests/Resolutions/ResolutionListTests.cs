using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Documents.Resolutions.Commands.ChangeControl;
using ODC.Modules.Documents.Resolutions.Commands.CreateResolution;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;
using ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;
using ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;
using ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;
using ODC.Modules.Documents.Resolutions.Queries.ListResolutions;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Resolutions;

/// <summary>
/// The lists of resolutions, the control board and the export.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ResolutionListTests(PostgresDatabase database) : ResolutionTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Each_list_holds_what_its_reader_works_on()
    {
        var (late, soon, reported) = await PrepareAsync();

        Assert.Equal([late, soon], await ListAsync(World.ReaderA, ResolutionListScope.Assigned, ResolutionListState.ToDo));
        Assert.Equal([late], await ListAsync(World.ReaderA, ResolutionListScope.Assigned, ResolutionListState.Overdue));
        Assert.Equal([soon], await ListAsync(World.ReaderA, ResolutionListScope.Assigned, ResolutionListState.Soon));
        Assert.Equal([reported], await ListAsync(World.UnitViewerHr, ResolutionListScope.Assigned, ResolutionListState.Reported));
        Assert.Equal([reported], await ListAsync(Head, ResolutionListScope.Issued, ResolutionListState.Reported));
        Assert.Equal(3, (await ListAsync(Head, ResolutionListScope.Issued, null)).Count);
        Assert.Empty(await ListAsync(World.ReaderA, ResolutionListScope.Issued, null));
        Assert.Empty(await ListAsync(World.ReaderA, ResolutionListScope.Controlled, null));
        Assert.Equal(3, (await ListAsync(World.RegistrarA, ResolutionListScope.Controlled, null)).Count);

        var home = await Member(World.ReaderA).SendAsync(new GetDashboardQuery());
        Assert.Equal((2, 2), (home.ResolutionsToDo, Assert.Single(home.Organizations).ResolutionsToDo));

        var found = (await Member(Head).SendAsync(new ListResolutionsQuery { Scope = ResolutionListScope.Issued, Search = "відповідь" })).Ok();
        Assert.Equal(3, found.TotalCount);
        Assert.Empty((await Member(Head).SendAsync(new ListResolutionsQuery { Scope = ResolutionListScope.Issued, Search = "100%" })).Ok().Items);
    }

    [Fact]
    public async Task The_list_is_sorted_by_every_column_with_one_order_among_equal_rows()
    {
        var role = World.World.AddRole("deputy", Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.Resolve);
        var deputy = World.Person("deputy.a@example.com", "Авраменко", "Андрій", World.World.A, role);
        var document = await RegisterAsync(submit: true, World.SignerA);
        var open = await GiveAsync(Head, document, "Вимоги зібрати", Today.AddDays(3), World.UnitViewerHr);
        var reported = await GiveAsync(deputy, document, "Акт скласти", null, World.SignerA2);
        var done = await GiveAsync(Head, document, "Баланс звірити", Today.AddDays(5), World.SignerA2);
        Assert.True((await ReportAsync(World.SignerA2, reported)).IsSuccess);
        Assert.True((await ReportAsync(World.SignerA2, done)).IsSuccess);
        Assert.True((await AcceptAsync(Head, done, World.SignerA2)).IsSuccess);
        Guid[] ofHead = [.. new[] { open, done }.Order()];
        Guid[] ofOne = [.. new[] { reported, done }.Order()];

        Assert.Equal([reported, done, open], await OrderAsync("text", descending: false));
        Assert.Equal([open, done, reported], await OrderAsync("text", descending: true));
        Assert.Equal([open, reported, done], await OrderAsync("state", descending: false));
        Assert.Equal([done, reported, open], await OrderAsync("state", descending: true));

        // One without a last day comes last both ways.
        Assert.Equal([open, done, reported], await OrderAsync("due", descending: false));
        Assert.Equal([done, open, reported], await OrderAsync("due", descending: true));
        Assert.Equal([reported, .. ofHead], await OrderAsync("author", descending: false));
        Assert.Equal([.. ofHead, reported], await OrderAsync("author", descending: true));
        Assert.Equal([.. ofOne, open], await OrderAsync("responsible", descending: false));
        Assert.Equal([open, .. ofOne], await OrderAsync("responsible", descending: true));
    }

    [Fact]
    public async Task What_was_taken_off_control_is_sorted_by_every_column()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var first = await GiveAsync(Head, document, "Вимоги зібрати", Today.AddDays(3), World.ReaderA);
        var second = await GiveAsync(Head, document, "Акт скласти", Today.AddDays(3), World.ReaderA);
        Assert.True((await Member(Head).SendAsync(new ChangeControlCommand(first, false, await ResolutionRevisionAsync(first), "Питання вирішено"))).IsSuccess);
        Pass(TimeSpan.FromHours(1));
        Assert.True((await Member(World.RegistrarA).SendAsync(new ChangeControlCommand(second, false, await ResolutionRevisionAsync(second), "Відкладено"))).IsSuccess);

        Assert.Equal([second, first], await RemovalsAsync(null, descending: false));
        Assert.Equal([first, second], await RemovalsAsync("removedAt", descending: false));
        Assert.Equal([second, first], await RemovalsAsync("removedAt", descending: true));
        foreach (var column in new[] { "text", "by", "reason" })
        {
            Assert.Equal([second, first], await RemovalsAsync(column, descending: false));
            Assert.Equal([first, second], await RemovalsAsync(column, descending: true));
        }
    }

    [Fact]
    public async Task The_board_counts_the_resolutions_under_control_by_their_responsible_people()
    {
        var (late, _, reported) = await PrepareAsync();
        Assert.True((await AcceptAsync(Head, reported, World.UnitViewerHr)).IsSuccess);
        Assert.True((await ReportAsync(World.ReaderA, late)).IsSuccess);
        Assert.True((await AcceptAsync(Head, late, World.ReaderA)).IsSuccess);

        var board = (await Member(Head).SendAsync(new GetControlBoardQuery(30))).Ok();

        Assert.Equal((1, 0, 1, 0, 1, 1), (board.Active, board.Overdue, board.DueSoon, board.Reported, board.InTime, board.Late));
        Assert.Equal((World.World.AHr.Id, 1, 0, 1, 1), Assert.Single(board.Units.Select(static u => (u.UnitId!.Value, u.Active, u.Overdue, u.InTime, u.Late))));
        Assert.Equal([World.ReaderA.Id, World.UnitViewerHr.Id], board.People.Select(static p => p.Person.Id));

        Assert.Equal(ErrorType.Validation, (await Member(Head).SendAsync(new GetControlBoardQuery(31))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new GetControlBoardQuery(30))).Failure());
    }

    [Fact]
    public async Task The_board_tells_what_was_not_executed_and_what_was_taken_off_control()
    {
        var (late, soon, _) = await PrepareAsync();
        var before = (await Member(Head).SendAsync(new GetControlBoardQuery(30))).Ok();
        Assert.Equal((1, 0), (before.NotExecuted, before.TakenOff));
        Assert.Equal(1, before.People.Single(p => p.Person.Id == World.ReaderA.Id).NotExecuted);
        Assert.Equal(1, Assert.Single(before.Units).NotExecuted);

        Assert.Equal(ErrorType.Validation, (await Member(Head).SendAsync(new ChangeControlCommand(soon, false, await ResolutionRevisionAsync(soon)))).Failure());
        Assert.True((await Member(Head).SendAsync(new ChangeControlCommand(late, false, await ResolutionRevisionAsync(late), "Питання вирішено"))).IsSuccess);

        var after = (await Member(Head).SendAsync(new GetControlBoardQuery(30))).Ok();
        Assert.Equal((0, 1), (after.NotExecuted, after.TakenOff));
        var removal = Assert.Single((await Member(Head).SendAsync(new ListControlRemovalsQuery { Days = 30 })).Ok().Items);
        Assert.Equal((late, Head.Id, "Питання вирішено", World.Clock.Now), (removal.Resolution.Id, removal.By.Id, removal.Reason, removal.RemovedAt));
        Assert.Equal(ErrorType.Validation, (await Member(Head).SendAsync(new ListControlRemovalsQuery { Days = 31 })).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ListControlRemovalsQuery { Days = 30 })).Failure());
    }

    [Fact]
    public async Task A_number_of_working_days_gives_the_day_by_the_calendar_of_the_organization()
    {
        await using (var db = World.OpenContext())
        {
            db.NonWorkingDays.Add(new NonWorkingDay(Today.AddDays(2), "Свято"));
            await db.SaveChangesAsync(Token);
        }

        // Wednesday and three working days: the Thursday, then past the holiday and the weekend the Monday and the Tuesday.
        Assert.Equal(new DateOnly(2026, 10, 27), (await Member(Head).SendAsync(new GetResolutionDueDayQuery(3))).Ok().Day);
        Assert.Equal(ErrorType.Validation, (await Member(Head).SendAsync(new GetResolutionDueDayQuery(0))).Failure());

        var document = await RegisterAsync(submit: true, World.SignerA);
        var id = (await Member(Head).SendAsync(new CreateResolutionCommand(document, new ResolutionDraft("Підготувати відповідь", null, false, [Leads(World.ReaderA)], 3)))).Ok();
        var row = Assert.Single((await SectionAsync(Head, document)).Items);
        Assert.Equal(((DateOnly?)new DateOnly(2026, 10, 27), (int?)3), (row.DueOn, row.WorkingDays));

        Assert.True((await Member(Head).SendAsync(new MoveResolutionDueCommand(id, null, "Чекаємо на лист", await ResolutionRevisionAsync(id), 4))).IsSuccess);
        var moved = Assert.Single((await SectionAsync(Head, document)).Items);
        Assert.Equal(((DateOnly?)new DateOnly(2026, 10, 28), (int?)4), (moved.DueOn, moved.WorkingDays));
        Assert.Equal((DateOnly?)new DateOnly(2026, 10, 27), Assert.Single(moved.DueChanges).PreviousDueOn);

        var both = await Member(Head).SendAsync(new MoveResolutionDueCommand(id, Today.AddDays(9), "Причина", await ResolutionRevisionAsync(id), 4));
        Assert.Equal("resolution_due", both.Error?.Code);
    }

    [Fact]
    public async Task An_export_holds_the_list_and_is_audited_without_the_searched_text()
    {
        await PrepareAsync();

        var file = (await Member(Head).SendAsync(new ExportResolutionsQuery(RegisterFormat.Csv, ResolutionListScope.Issued, null, "відповідь"))).Ok();

        using var reader = new StreamReader(file.Content);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Equal(3, text.Split("Підготувати відповідь").Length - 1);
        Assert.Contains("Прострочено", text, StringComparison.Ordinal);
        Assert.Contains("Є звіт", text, StringComparison.Ordinal);
        var details = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.ResolutionsExported).Details;
        Assert.DoesNotContain("відповідь", details, StringComparison.Ordinal);
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerA).SendAsync(new ExportResolutionsQuery(RegisterFormat.Csv, ResolutionListScope.Assigned, null, null))).Failure());
    }

    [Fact]
    public void A_guest_never_holds_the_permissions_of_resolutions()
    {
        Assert.DoesNotContain(Permissions.Documents.Resolve, OrganizationPermissions.Participant.AsEnumerable());
        Assert.DoesNotContain(Permissions.Documents.Control, OrganizationPermissions.Participant.AsEnumerable());
    }

    private async Task<(Guid Late, Guid Soon, Guid Reported)> PrepareAsync()
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        var late = (await WriteAsync(Head, document, Today, Leads(World.ReaderA))).Ok();
        var soon = (await WriteAsync(Head, document, Today.AddDays(3), Leads(World.ReaderA))).Ok();
        var reported = (await WriteAsync(Head, document, null, Leads(World.UnitViewerHr))).Ok();
        Assert.True((await ReportAsync(World.UnitViewerHr, reported)).IsSuccess);
        Pass(TimeSpan.FromDays(1));
        return (late, soon, reported);
    }

    private async Task<Guid> GiveAsync(User author, Guid document, string text, DateOnly? dueOn, User responsible)
        => (await Member(author).SendAsync(new CreateResolutionCommand(document, new ResolutionDraft(text, dueOn, true, [Leads(responsible)])))).Ok();

    private async Task<List<Guid>> OrderAsync(string sortBy, bool descending)
        => [.. (await Member(World.RegistrarA).SendAsync(new ListResolutionsQuery { Scope = ResolutionListScope.Controlled, SortBy = sortBy, Descending = descending })).Ok().Items.Select(static r => r.Id)];

    private async Task<List<Guid>> RemovalsAsync(string? sortBy, bool descending)
        => [.. (await Member(Head).SendAsync(new ListControlRemovalsQuery { Days = 30, SortBy = sortBy, Descending = descending })).Ok().Items.Select(static c => c.Resolution.Id)];

    private async Task<List<Guid>> ListAsync(User reader, ResolutionListScope scope, ResolutionListState? state)
        => [.. (await Member(reader).SendAsync(new ListResolutionsQuery { Scope = scope, State = state })).Ok().Items.Select(static r => r.Id)];
}
