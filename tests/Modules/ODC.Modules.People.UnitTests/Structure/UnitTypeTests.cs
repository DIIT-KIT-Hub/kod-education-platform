using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;
using ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Structure;

/// <summary>
/// The catalog of unit types: shared by every organization, so only an administrator of all organizations changes it.
/// </summary>
public sealed class UnitTypeTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitTypeTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public UnitTypeTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_administrator_of_all_organizations_creates_reads_changes_and_deletes_a_type()
    {
        var admin = _world.As(_world.Admin);

        var id = (await admin.SendAsync(new CreateUnitTypeCommand(Save(" faculty ", "Факультет", "graduation-cap", sortOrder: 5)))).Ok();
        var created = (await admin.SendAsync(new GetUnitTypeQuery(id))).Ok();
        Assert.Equal("FACULTY", created.Code);
        Assert.Equal("graduation-cap", created.Icon);
        Assert.Equal(0, created.UnitCount);

        Assert.True((await admin.SendAsync(new UpdateUnitTypeCommand(id, Save("FACULTY", "Інститут", "landmark", sortOrder: 1)))).IsSuccess);
        var changed = (await admin.SendAsync(new GetUnitTypeQuery(id))).Ok();
        Assert.Equal("Інститут", changed.Name);
        Assert.Equal(1, changed.SortOrder);

        Assert.True((await admin.SendAsync(new DeleteUnitTypeCommand(id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetUnitTypeQuery(id))).Failure());
    }

    [Fact]
    public async Task The_list_is_ordered_and_counts_the_units_of_each_type()
    {
        var types = (await _world.As(_world.Admin).SendAsync(new ListUnitTypesQuery())).Ok();

        var organization = types.Single(t => t.Id == _world.OrganizationType.Id);
        var division = types.Single(t => t.Id == _world.DivisionType.Id);
        Assert.Equal(3, organization.UnitCount);
        Assert.Equal(3, division.UnitCount);
        Assert.True(organization.IsOrganization);
        Assert.Equal(types.OrderBy(static t => t.SortOrder).Select(static t => t.Id), types.Select(static t => t.Id));
    }

    [Fact]
    public async Task Codes_and_names_are_unique()
    {
        var admin = _world.As(_world.Admin);

        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new CreateUnitTypeCommand(Save("division", "Інший")))).Failure());
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new CreateUnitTypeCommand(Save("OTHER", _world.DivisionType.Name)))).Failure());
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new UpdateUnitTypeCommand(_world.DivisionType.Id, Save("ORGANIZATION", "Відділ")))).Failure());
    }

    [Fact]
    public async Task A_type_with_an_empty_name_or_a_bad_code_is_refused()
    {
        var admin = _world.As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new CreateUnitTypeCommand(Save("SECTOR", " ")))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new CreateUnitTypeCommand(Save(" ", "Сектор")))).Failure());
    }

    [Fact]
    public async Task A_type_of_existing_units_is_not_deleted()
    {
        var result = await _world.As(_world.Admin).SendAsync(new DeleteUnitTypeCommand(_world.DivisionType.Id));

        Assert.Equal(ErrorType.Conflict, result.Failure());
        Assert.Contains("(3)", result.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_type_of_top_level_organizations_stays_an_organization()
    {
        var result = await _world.As(_world.Admin).SendAsync(new UpdateUnitTypeCommand(_world.OrganizationType.Id, Save("ORGANIZATION", "Організація", isOrganization: false)));

        Assert.Equal(ErrorType.Conflict, result.Failure());
    }

    [Fact]
    public async Task The_organization_flag_of_a_type_changes_only_while_no_unit_has_it()
    {
        // Audit finding TEN-06: only the root units were counted, so an edit of the shared catalog put every nested
        // organization of the type under the administrators above it — and the mark on a department's type took the
        // departments away from them.
        var token = TestContext.Current.CancellationToken;
        var branch = new UnitType("BRANCH", "Філія", isOrganization: true);
        _world.Master.UnitTypes.Add(branch);
        await _world.Master.SaveChangesAsync(token);
        var admin = _world.As(_world.Admin);
        Assert.True((await admin.SendAsync(new UpdateUnitTypeCommand(branch.Id, Save("BRANCH", "Філія")))).IsSuccess);
        Assert.True((await admin.SendAsync(new UpdateUnitTypeCommand(branch.Id, Save("BRANCH", "Філія", isOrganization: true)))).IsSuccess);

        _world.Db.OrganizationUnits.Add(new OrganizationUnit("B-SUB", "Філія організації Б", branch.Id, _world.B.Id));
        await _world.Db.SaveChangesAsync(token);
        var cleared = await admin.SendAsync(new UpdateUnitTypeCommand(branch.Id, Save("BRANCH", "Філія")));
        var set = await admin.SendAsync(new UpdateUnitTypeCommand(_world.DivisionType.Id, Save("DIVISION", "Відділ", isOrganization: true)));

        Assert.Equal(ErrorType.Conflict, cleared.Failure());
        Assert.Contains("вкладені організації (1)", cleared.Error?.Message, StringComparison.Ordinal);
        Assert.Equal(ErrorType.Conflict, set.Failure());
        Assert.Contains("підрозділи (3)", set.Error?.Message, StringComparison.Ordinal);
        Assert.Equal([(branch.Id, true), (_world.DivisionType.Id, false)], [Flag(branch.Id), Flag(_world.DivisionType.Id)]);

        // Everything else of a type in use still changes.
        Assert.True((await admin.SendAsync(new UpdateUnitTypeCommand(branch.Id, Save("BRANCH", "Відокремлена філія", isOrganization: true)))).IsSuccess);
    }

    [Fact]
    public async Task A_type_is_neither_deleted_nor_marked_while_an_organization_does_not_answer_or_is_being_created_with_it()
    {
        var unused = new UnitType("UNUSED", "Невживаний", isOrganization: true);
        _world.Master.UnitTypes.Add(unused);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var silent = _world.As(_world.Admin, static services => services.AddSingleton<IAcrossOrganizations>(static provider => new SingleOrganization(provider) { Incomplete = true }));

        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => silent.SendAsync(new DeleteUnitTypeCommand(unused.Id)));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => silent.SendAsync(new UpdateUnitTypeCommand(unused.Id, Save("UNUSED", "Невживаний"))));

        // The root unit of an organization being created is not in its database yet.
        var created = new Organization(Guid.NewGuid(), "NEW", "Нова", "odc_tests_org_new");
        created.BeginCreation("owner", "app", "files", unused.Id);
        _world.Master.Organizations.Add(created);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var admin = _world.As(_world.Admin);
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new DeleteUnitTypeCommand(unused.Id))).Failure());
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new UpdateUnitTypeCommand(unused.Id, Save("UNUSED", "Невживаний")))).Failure());
    }

    [Fact]
    public async Task Unknown_types_are_not_found()
    {
        var admin = _world.As(_world.Admin);

        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new UpdateUnitTypeCommand(Guid.NewGuid(), Save("X", "Х")))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new DeleteUnitTypeCommand(Guid.NewGuid()))).Failure());
    }

    [Fact]
    public async Task A_steward_of_one_organization_reads_the_catalog_but_does_not_change_it()
    {
        var steward = _world.As(_world.StewardA);

        Assert.True((await steward.SendAsync(new ListUnitTypesQuery())).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new CreateUnitTypeCommand(Save("SECTOR", "Сектор")))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new UpdateUnitTypeCommand(_world.DivisionType.Id, Save("DIVISION", "Відділ")))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new DeleteUnitTypeCommand(_world.DivisionType.Id))).Failure());
    }

    [Fact]
    public async Task An_employee_does_not_reach_the_catalog()
    {
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeA).SendAsync(new ListUnitTypesQuery())).Failure());
    }

    /// <summary>
    /// Builds the data of a type.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="icon">The Lucide icon name.</param>
    /// <param name="isOrganization">Whether units of this type are organizations.</param>
    /// <param name="sortOrder">The position in lists.</param>
    /// <returns>The data.</returns>
    private static UnitTypeFormDto Save(string code, string name, string? icon = null, bool isOrganization = false, int sortOrder = 10)
        => new(code, name, null, icon, isOrganization, sortOrder);

    /// <summary>
    /// Reads whether a type marks organizations.
    /// </summary>
    /// <param name="id">The type.</param>
    /// <returns>The type with its flag.</returns>
    private (Guid Id, bool IsOrganization) Flag(Guid id) => (id, _world.Master.UnitTypes.AsNoTracking().Single(t => t.Id == id).IsOrganization);
}
