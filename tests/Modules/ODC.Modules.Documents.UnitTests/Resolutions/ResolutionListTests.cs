using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;
using ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;
using ODC.Modules.Documents.Resolutions.Queries.ListResolutions;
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

    private async Task<List<Guid>> ListAsync(User reader, ResolutionListScope scope, ResolutionListState? state)
        => [.. (await Member(reader).SendAsync(new ListResolutionsQuery { Scope = scope, State = state })).Ok().Items.Select(static r => r.Id)];
}
