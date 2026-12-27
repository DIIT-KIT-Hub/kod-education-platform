using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Structure.Units.Commands.CreateUnit;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Queries.GetUnit;
using ODC.Modules.People.Structure.Units.Queries.ListUnits;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.UnitTests.Structure;

/// <summary>
/// The administration of units: the list with its filters and orders, and the rules of moving a unit.
/// </summary>
public sealed class UnitAdministrationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitAdministrationTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public UnitAdministrationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_list_is_filtered_by_organization_type_and_text()
    {
        var admin = _world.As(_world.Admin);

        var ofA = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, OrganizationId = _world.A.Id });
        var divisions = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, TypeId = _world.DivisionType.Id });
        var found = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, Search = "B-PROJ" });

        Assert.Equal(new[] { _world.A.Id, _world.AHr.Id, _world.S.Id, _world.SDev.Id }.Order(), ofA.Select(static u => u.Id).Order());
        Assert.Equal(new[] { _world.AHr.Id, _world.SDev.Id, _world.BProj.Id }.Order(), divisions.Select(static u => u.Id).Order());
        var project = Assert.Single(found);
        Assert.Equal((_world.BProj.Id, (string?)_world.B.Name, _world.DivisionType.Id), (project.Id, project.ParentName, project.Type.Id));
        Assert.Equal(_world.Db.StaffPositions.Count(p => p.OrganizationUnitId == _world.BProj.Id), project.StaffCount);
        Assert.Empty(await ListAsync(admin, new ListUnitsQuery { PageSize = 100, Search = "S-DEV", OrganizationId = _world.B.Id }));
    }

    [Fact]
    public async Task The_list_is_ordered_by_name_code_or_type_either_way()
    {
        var admin = _world.As(_world.Admin);

        var byName = await ListAsync(admin, new ListUnitsQuery { PageSize = 100 });
        var byCodeDescending = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "code", Descending = true });
        var byType = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "type" });
        var byTypeDescending = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "type", Descending = true });

        Assert.Equal(byName.Select(static u => u.Name).Order(StringComparer.Ordinal), byName.Select(static u => u.Name));
        Assert.Equal((_world.SDev.Id, _world.A.Id), (byCodeDescending[0].Id, byCodeDescending[^1].Id));

        // «Відділ» comes before «Організація»: the divisions first, and last the other way round.
        Assert.Equal([.. Enumerable.Repeat(_world.DivisionType.Id, 3), .. Enumerable.Repeat(_world.OrganizationType.Id, 3)], byType.Select(static u => u.Type.Id));
        Assert.Equal([.. Enumerable.Repeat(_world.OrganizationType.Id, 3), .. Enumerable.Repeat(_world.DivisionType.Id, 3)], byTypeDescending.Select(static u => u.Type.Id));
    }

    [Fact]
    public async Task The_list_is_ordered_by_staff_or_status_either_way_and_then_by_name()
    {
        // The staff: A-HR and B-PROJ 4, A and S-DEV 1, B and S none.
        var admin = _world.As(_world.Admin);
        _world.S.SetActive(false);
        _world.Db.SaveChanges();

        var byStaff = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "staff" });
        var byStaffDescending = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "staff", Descending = true });
        var byStatus = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "status" });
        var byStatusDescending = await ListAsync(admin, new ListUnitsQuery { PageSize = 100, SortBy = "status", Descending = true });

        Assert.Equal(["B", "S", "A", "S-DEV", "A-HR", "B-PROJ"], byStaff.Select(static u => u.Code));
        Assert.Equal(["A-HR", "B-PROJ", "A", "S-DEV", "B", "S"], byStaffDescending.Select(static u => u.Code));
        Assert.Equal(_world.S.Id, byStatus[^1].Id);
        Assert.Equal(_world.A.Id, byStatus[0].Id);
        Assert.Equal([_world.S.Id, _world.A.Id], byStatusDescending.Take(2).Select(static u => u.Id));
    }

    [Fact]
    public async Task A_whole_organization_is_created_or_changed_only_after_a_fresh_confirmation()
    {
        // Review SF-2: suspending an organization asked for the second factor, creating or renaming one did not.
        var admin = _world.As(_world.Admin, static services => services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false }));

        var created = await admin.SendAsync(new CreateUnitCommand(Unit("NEW-ORG", _world.OrganizationType.Id, null)));
        var changed = await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A-NEW", _world.OrganizationType.Id, null)));

        Assert.Equal((ErrorType.Forbidden, RequiresStepUpAttribute.ErrorCode), (created.Failure(), created.Error?.Code));
        Assert.Equal((ErrorType.Forbidden, RequiresStepUpAttribute.ErrorCode), (changed.Failure(), changed.Error?.Code));
        Assert.Equal("A", _world.Db.OrganizationUnits.AsNoTracking().Single(u => u.Id == _world.A.Id).Code);
        Assert.False(_world.Db.OrganizationUnits.Any(static u => u.Code == "NEW-ORG"));

        // An ordinary unit asks for nothing more than before.
        Assert.True((await admin.SendAsync(new CreateUnitCommand(Unit("A-LAW", _world.DivisionType.Id, _world.A.Id)))).IsSuccess);
        Assert.True((await admin.SendAsync(new UpdateUnitCommand(_world.AHr.Id, Unit("A-HR", _world.DivisionType.Id, _world.A.Id)))).IsSuccess);
    }

    [Fact]
    public async Task Only_an_organization_has_a_code_of_the_state_register()
    {
        var admin = _world.As(_world.Admin);
        string? CodeOf(Guid id) => _world.Db.OrganizationUnits.AsNoTracking().Single(u => u.Id == id).Edrpou;
        var top = Unit("A", _world.OrganizationType.Id, null);

        Assert.True((await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, top with { Edrpou = " 00032112 " }))).IsSuccess);
        Assert.Equal("00032112", CodeOf(_world.A.Id));
        Assert.Equal("00032112", (await admin.SendAsync(new GetUnitQuery(_world.A.Id))).Ok().Edrpou);

        // A client that knows nothing of the code keeps it; a wrong one changes nothing; an empty one takes it off.
        Assert.True((await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, top))).IsSuccess);
        Assert.Equal("00032112", CodeOf(_world.A.Id));
        Assert.False((await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, top with { Edrpou = "00032113" }))).IsSuccess);
        Assert.Equal("00032112", CodeOf(_world.A.Id));
        Assert.True((await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, top with { Edrpou = string.Empty }))).IsSuccess);
        Assert.Null(CodeOf(_world.A.Id));

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateUnitCommand(_world.AHr.Id, Unit("A-HR", _world.DivisionType.Id, _world.A.Id) with { Edrpou = "00032112" }))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new CreateUnitCommand(Unit("NEW-ORG", _world.OrganizationType.Id, null) with { Edrpou = "00032112" }))).Failure());
    }

    [Fact]
    public async Task The_code_of_an_organization_changes_only_after_a_fresh_confirmation()
    {
        var admin = _world.As(_world.Admin, static services => services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false }));

        var changed = await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A", _world.OrganizationType.Id, null) with { Edrpou = "00032112" }));

        Assert.Equal((ErrorType.Forbidden, RequiresStepUpAttribute.ErrorCode), (changed.Failure(), changed.Error?.Code));
        Assert.Null(_world.Db.OrganizationUnits.AsNoTracking().Single(u => u.Id == _world.A.Id).Edrpou);
    }

    [Fact]
    public async Task A_unit_moves_within_its_organization_but_never_to_the_top_or_under_itself()
    {
        var admin = _world.As(_world.Admin);

        Assert.True((await admin.SendAsync(new UpdateUnitCommand(_world.AHr.Id, Unit("A-HR", _world.DivisionType.Id, _world.S.Id)))).IsSuccess);
        Assert.Equal(_world.S.Id, _world.Db.OrganizationUnits.AsNoTracking().Single(u => u.Id == _world.AHr.Id).ParentId);

        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new UpdateUnitCommand(Guid.NewGuid(), Unit("X", _world.DivisionType.Id, _world.A.Id)))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateUnitCommand(_world.AHr.Id, Unit("A-HR", _world.DivisionType.Id, null)))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateUnitCommand(_world.A.Id, Unit("A", _world.OrganizationType.Id, _world.B.Id)))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateUnitCommand(_world.S.Id, Unit("S", _world.OrganizationType.Id, _world.SDev.Id)))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateUnitCommand(_world.S.Id, Unit("S", _world.OrganizationType.Id, _world.S.Id)))).Failure());

        var s = _world.Db.OrganizationUnits.AsNoTracking().Single(u => u.Id == _world.S.Id);
        Assert.Equal((_world.A.Id, "S"), (s.ParentId, s.Code));
    }

    /// <summary>
    /// Lists units and expects the request to succeed.
    /// </summary>
    /// <param name="services">The services of the user.</param>
    /// <param name="query">The query.</param>
    /// <returns>The items.</returns>
    private static async Task<IReadOnlyList<UnitListItemDto>> ListAsync(TwoOrganizations.Services services, ListUnitsQuery query)
        => (await services.SendAsync(query)).Ok().Items;

    /// <summary>
    /// Builds the data of a unit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="typeId">The type.</param>
    /// <param name="parentId">The parent.</param>
    /// <returns>The data.</returns>
    private static UnitFormDto Unit(string code, Guid typeId, Guid? parentId)
        => new(code, $"Підрозділ {code}", null, typeId, parentId, 0, IsActive: true);
}
