using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Audit.Dtos;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Modules.People.Audit.Services;
using ODC.Modules.People.Roles.Commands.CreateRole;
using ODC.Modules.People.Roles.Commands.DeleteRole;
using ODC.Modules.People.Roles.Commands.UpdateRole;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.GetRole;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Modules.People.Roles.Queries.ListRoles;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Roles;

/// <summary>
/// Roles and their permissions (cabinet-wide, <c>roles.manage</c>) and the audit log (<c>audit.view</c>).
/// </summary>
public sealed class RoleAndAuditTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases (a second connection saves what another request would).
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The SQL both databases of the world are sent (the audit log's reads: review R5-12).
    /// </summary>
    private readonly SqlRecorder _sql = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="RoleAndAuditTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public RoleAndAuditTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(
            new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(_sql).Options,
            new DbContextOptionsBuilder<OrganizationDbContext>(database.OrganizationOptions).AddInterceptors(_sql).Options);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_administrator_creates_a_role_with_a_lower_case_code_and_its_permissions()
    {
        var admin = _world.As(_world.Admin);

        var id = (await admin.SendAsync(new CreateRoleCommand(Save(" Archivist ", "Архіваріус", Permissions.Documents.View, Permissions.Documents.Manage)))).Ok();

        var role = (await admin.SendAsync(new GetRoleQuery(id))).Ok();
        Assert.Equal("archivist", role.Code);
        Assert.Equal("Архіваріус", role.Name);
        Assert.False(role.IsSystem);
        Assert.Equal(new[] { Permissions.Documents.Manage, Permissions.Documents.View }.Order(), role.Permissions.Order());
        Assert.Equal(0, role.UserCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Головний")]
    [InlineData("chief editor")]
    [InlineData("chief_editor")]
    public async Task A_role_code_holds_only_latin_letters_digits_and_dashes(string code)
    {
        var result = await _world.As(_world.Admin).SendAsync(new CreateRoleCommand(Save(code, "Редактор")));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task Codes_and_names_of_roles_are_unique_ignoring_case_and_spaces()
    {
        var admin = _world.As(_world.Admin);
        (await admin.SendAsync(new CreateRoleCommand(Save("editor", "Редактор")))).Ok();

        var sameCode = await admin.SendAsync(new CreateRoleCommand(Save("EDITOR", "Інша назва")));
        var sameName = await admin.SendAsync(new CreateRoleCommand(Save("editor-2", "  редактор ")));

        Assert.Equal(ErrorType.Conflict, sameCode.Failure());
        Assert.Equal(ErrorType.Conflict, sameName.Failure());
        Assert.Contains("редактор", sameName.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_role_saved_at_the_same_moment_as_another_of_its_name_or_code_is_refused_with_the_conflict()
    {
        // Review I8.3: the check before the save cannot see a role another request is saving at that moment; the
        // unique indexes refuse the second one, answered with the conflict of the check.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var other = new MasterDbContext(_database.MasterOptions))
        {
            other.Roles.Add(new Role("archivist", "Архіваріус", null, isSystem: false));
            await other.SaveChangesAsync(cancellationToken);
        }

        var sameName = new Role("archivist-2", " архіваріус ", null, isSystem: false);
        _world.Master.Roles.Add(sameName);
        var byName = await RoleRules.SaveAsync(_world.Master, sameName, cancellationToken);
        _world.Master.Entry(sameName).State = EntityState.Detached;
        var sameCode = new Role("archivist", "Інший архіваріус", null, isSystem: false);
        _world.Master.Roles.Add(sameCode);
        var byCode = await RoleRules.SaveAsync(_world.Master, sameCode, cancellationToken);
        _world.Master.Entry(sameCode).State = EntityState.Detached;

        Assert.Equal((ErrorType.Conflict, "Роль із назвою «архіваріус» вже існує."), (byName?.Type, byName?.Message));
        Assert.Equal((ErrorType.Conflict, "Роль із кодом «archivist» вже існує."), (byCode?.Type, byCode?.Message));
        Assert.Equal(1, await _world.Master.Roles.CountAsync(static r => r.Code.StartsWith("archivist"), cancellationToken));
    }

    [Fact]
    public void A_predefined_role_a_release_brings_takes_a_free_name()
    {
        // A role an administrator made already has the name of the new predefined role (names are unique).
        Role[] roles = [new("my-admin", "Адміністратор", null, isSystem: false)];
        Assert.Equal("Адміністратор (system-admin)", Role.FreeName("Адміністратор", SystemRoles.Administrator, roles));
        Assert.Equal("Адміністратор (system-admin 2)", Role.FreeName("Адміністратор", SystemRoles.Administrator, [.. roles, new("x", "адміністратор (SYSTEM-ADMIN)", null, isSystem: false)]));
        Assert.Equal("Працівник", Role.FreeName("Працівник", SystemRoles.Employee, roles));
    }

    [Fact]
    public async Task An_unknown_permission_or_an_empty_name_is_refused()
    {
        var admin = _world.As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new CreateRoleCommand(Save("x", "Хакер", "everything.all")))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new CreateRoleCommand(Save("y", " ")))).Failure());
    }

    [Fact]
    public async Task A_role_is_renamed_and_its_permissions_are_replaced()
    {
        var admin = _world.As(_world.Admin);
        var id = (await admin.SendAsync(new CreateRoleCommand(Save("clerk", "Діловод", Permissions.Documents.View)))).Ok();

        var result = await admin.SendAsync(new UpdateRoleCommand(id, new RoleFormDto("ignored", "Старший діловод", "Опис", [Permissions.Documents.Create], IsLeadership: true)));

        Assert.True(result.IsSuccess);
        var role = (await admin.SendAsync(new GetRoleQuery(id))).Ok();
        Assert.Equal("clerk", role.Code);
        Assert.Equal("Старший діловод", role.Name);
        Assert.Equal("Опис", role.Description);
        Assert.True(role.IsLeadership);
        Assert.Equal([Permissions.Documents.Create], role.Permissions);
    }

    [Fact]
    public async Task Taking_a_platform_wide_permission_away_ends_the_sessions_of_the_holders()
    {
        var identity = new ScriptedIdentity(_world.Master);
        var admin = _world.As(_world.Admin, identity.Register);
        var help = _world.HelpDesk;

        // Changing the name or adding permissions keeps everyone signed in.
        Assert.True((await admin.SendAsync(new UpdateRoleCommand(help.Id, new RoleFormDto(help.Code, "Підтримка", null, [Permissions.Tickets.Manage, Permissions.Documents.View, Permissions.Chats.Use], IsLeadership: false)))).IsSuccess);
        Assert.Empty(identity.Calls);

        // Taking an organization's permission away is applied at the next request; a platform-wide one ends the sessions.
        Assert.True((await admin.SendAsync(new UpdateRoleCommand(help.Id, new RoleFormDto(help.Code, "Підтримка", null, [Permissions.Tickets.Manage, Permissions.Chats.Use], IsLeadership: false)))).IsSuccess);
        Assert.Empty(identity.Calls);
        Assert.True((await admin.SendAsync(new UpdateRoleCommand(help.Id, new RoleFormDto(help.Code, "Підтримка", null, [Permissions.Chats.Use], IsLeadership: false)))).IsSuccess);
        Assert.Equal([$"InvalidateSessions {_world.HelpDeskB.Email}"], identity.Calls);
    }

    [Fact]
    public async Task A_refused_change_of_a_role_leaves_it_as_it_was()
    {
        var admin = _world.As(_world.Admin);
        var id = (await admin.SendAsync(new CreateRoleCommand(Save("clerk", "Діловод", Permissions.Documents.View)))).Ok();

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateRoleCommand(id, new RoleFormDto("clerk", "Діловод", null, ["documents.everything"], IsLeadership: true)))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateRoleCommand(id, new RoleFormDto("clerk", " ", null, [], IsLeadership: true)))).Failure());

        var role = (await _world.As(_world.Admin).SendAsync(new GetRoleQuery(id))).Ok();
        Assert.Equal(("Діловод", false), (role.Name, role.IsLeadership));
        Assert.Equal([Permissions.Documents.View], role.Permissions);
    }

    [Fact]
    public async Task A_role_cannot_take_the_name_of_another_one_but_keeps_its_own()
    {
        var admin = _world.As(_world.Admin);
        var id = (await admin.SendAsync(new CreateRoleCommand(Save("clerk", "Діловод")))).Ok();

        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new UpdateRoleCommand(id, Save("clerk", _world.Employee.Name)))).Failure());
        Assert.True((await admin.SendAsync(new UpdateRoleCommand(id, Save("clerk", "ДІЛОВОД")))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new UpdateRoleCommand(Guid.NewGuid(), Save("z", "Ніхто")))).Failure());
    }

    [Fact]
    public async Task The_administrator_role_always_keeps_every_permission()
    {
        var admin = _world.As(_world.Admin);

        Assert.True((await admin.SendAsync(new UpdateRoleCommand(_world.Administrator.Id, Save("system-admin", "Адміністратор", Permissions.Chats.Use)))).IsSuccess);

        var role = (await admin.SendAsync(new GetRoleQuery(_world.Administrator.Id))).Ok();
        Assert.True(role.IsAdministrator);
        Assert.Equal(Permissions.Codes.Order(), role.Permissions.Order());
    }

    [Fact]
    public async Task A_role_in_use_or_a_system_role_is_not_deleted()
    {
        var admin = _world.As(_world.Admin);
        var unused = (await admin.SendAsync(new CreateRoleCommand(Save("temp", "Тимчасова")))).Ok();

        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new DeleteRoleCommand(_world.Steward.Id))).Failure());
        var system = new Role("sys", "Системна", null, isSystem: true);
        _world.Master.Roles.Add(system);
        _world.Master.SaveChanges();
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new DeleteRoleCommand(system.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new DeleteRoleCommand(Guid.NewGuid()))).Failure());
        Assert.True((await admin.SendAsync(new DeleteRoleCommand(unused))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetRoleQuery(unused))).Failure());
    }

    [Fact]
    public async Task The_role_list_counts_users_and_permissions_searches_and_sorts()
    {
        var admin = _world.As(_world.Admin);

        var all = (await admin.SendAsync(new ListRolesQuery())).Ok();
        var employee = all.Items.Single(r => r.Id == _world.Employee.Id);
        Assert.Equal(_world.Db.StaffPositions.Where(p => p.RoleId == _world.Employee.Id).Select(static p => p.UserId).Distinct().Count(), employee.UserCount);
        Assert.Equal(2, employee.PermissionCount);

        var found = (await admin.SendAsync(new ListRolesQuery { Search = "steward" })).Ok();
        Assert.Equal(_world.Steward.Id, Assert.Single(found.Items).Id);

        var byCode = (await admin.SendAsync(new ListRolesQuery { SortBy = "code", Descending = true })).Ok();
        Assert.Equal(byCode.Items.Select(static r => r.Code).OrderDescending(StringComparer.Ordinal), byCode.Items.Select(static r => r.Code));
        var options = await admin.SendAsync(new ListRoleOptionsQuery());
        Assert.Equal(all.TotalCount, options.Count);
    }

    [Fact]
    public async Task The_role_list_is_sorted_by_kind_permissions_and_users_either_way_and_then_by_name()
    {
        // One person holds each of the other roles; nobody the predefined one, which grants nothing.
        _world.Master.Roles.Add(new Role("sys", "zz-system", null, isSystem: true));
        _world.Steward.Update(_world.Steward.Name, null, isLeadership: true);
        _world.Administrator.SetPermissions([.. Permissions.Codes]);
        _world.Master.SaveChanges();

        Assert.Equal("sys", (await SortedAsync("kind", descending: false))[0]);
        Assert.Equal("steward", (await SortedAsync("kind", descending: false))[^1]);
        Assert.Equal("steward", (await SortedAsync("kind", descending: true))[0]);
        Assert.Equal("sys", (await SortedAsync("kind", descending: true))[^1]);

        Assert.Equal(("sys", "system-admin"), Ends(await SortedAsync("permissions", descending: false)));
        Assert.Equal(("system-admin", "sys"), Ends(await SortedAsync("permissions", descending: true)));

        Assert.Equal(["sys", "help-desk", "hr-specialist", "steward", "system-admin", "employee"], await SortedAsync("users", descending: false));
        Assert.Equal(["employee", "help-desk", "hr-specialist", "steward", "system-admin", "sys"], await SortedAsync("users", descending: true));

        // The numbers shown are those the list is sorted by, also on a page of a few.
        var top = Assert.Single((await _world.As(_world.Admin).SendAsync(new ListRolesQuery { PageSize = 1, SortBy = "users", Descending = true })).Ok().Items);
        Assert.Equal(("employee", 5), (top.Code, top.UserCount));

        static (string First, string Last) Ends(List<string> codes) => (codes[0], codes[^1]);
        async Task<List<string>> SortedAsync(string sortBy, bool descending)
            => [.. (await _world.As(_world.Admin).SendAsync(new ListRolesQuery { PageSize = 100, SortBy = sortBy, Descending = descending })).Ok().Items.Select(static r => r.Code)];
    }

    [Fact]
    public async Task Only_a_holder_of_roles_manage_works_with_roles()
    {
        var hr = _world.As(_world.HrA);

        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new ListRolesQuery())).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new GetRoleQuery(_world.Employee.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new CreateRoleCommand(Save("x", "Х")))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new UpdateRoleCommand(_world.Employee.Id, Save("x", "Х")))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new DeleteRoleCommand(_world.Employee.Id))).Failure());
    }

    [Fact]
    public async Task The_audit_log_filters_by_category_kyiv_days_and_text_newest_first()
    {
        Audit(new DateTimeOffset(2026, 10, 1, 21, 30, 0, TimeSpan.Zero), AuditActions.SignIn, "Шевченко Тарас", "Пароль + автентифікатор", "10.0.0.1");
        Audit(new DateTimeOffset(2026, 10, 2, 8, 0, 0, TimeSpan.Zero), AuditActions.DocumentCreated, "Коваленко Марія", "2026/000001 «Наказ»", "10.0.0.2");
        Audit(new DateTimeOffset(2026, 10, 3, 8, 0, 0, TimeSpan.Zero), AuditActions.DocumentSigned, "Коваленко Марія", "2026/000001: CAdES", "10.0.0.3");
        var auditor = _world.As(_world.Admin);

        var all = (await auditor.SendAsync(new ListAuditEntriesQuery())).Ok();
        Assert.Equal([AuditActions.DocumentSigned, AuditActions.DocumentCreated, AuditActions.SignIn], all.Items.Select(static e => e.Action));

        var documents = (await auditor.SendAsync(new ListAuditEntriesQuery { Action = "documents" })).Ok();
        Assert.Equal(2, documents.TotalCount);

        // 21:30 UTC on 1 October is already 2 October in Kyiv.
        var second = (await auditor.SendAsync(new ListAuditEntriesQuery { From = new DateOnly(2026, 10, 2), To = new DateOnly(2026, 10, 2) })).Ok();
        Assert.Equal(new[] { AuditActions.DocumentCreated, AuditActions.SignIn }.Order(StringComparer.Ordinal), second.Items.Select(static e => e.Action).Order(StringComparer.Ordinal));

        // The whole calendar is a period like any other (security test of 2026-12-28, S3-01: it answered 500).
        var whole = (await auditor.SendAsync(new ListAuditEntriesQuery { From = DateOnly.MinValue, To = DateOnly.MaxValue })).Ok();
        Assert.Equal(all.TotalCount, whole.TotalCount);

        Assert.Single((await auditor.SendAsync(new ListAuditEntriesQuery { Search = "CAdES" })).Ok().Items);
        Assert.Single((await auditor.SendAsync(new ListAuditEntriesQuery { Search = "10.0.0.1" })).Ok().Items);
        Assert.Equal(2, (await auditor.SendAsync(new ListAuditEntriesQuery { Search = "Коваленко" })).Ok().TotalCount);

        var oldest = (await auditor.SendAsync(new ListAuditEntriesQuery { SortBy = "occurred", Descending = false })).Ok();
        Assert.Equal(AuditActions.SignIn, oldest.Items[0].Action);
    }

    [Fact]
    public async Task Reading_the_log_is_audited_apart_and_the_code_of_a_request_finds_its_entries()
    {
        const string Trace = "0af7651916cd43dd8448eb211c80319c";
        _world.Db.AuditEntries.Add(new AuditEntry(new DateTimeOffset(2026, 10, 2, 8, 0, 0, TimeSpan.Zero), AuditActions.DocumentCreated, null, "Коваленко Марія", null, null, "2026/000001 «Наказ»", "10.0.0.2", Trace, "Firefox/150.0"));
        _world.Db.SaveChanges();
        Audit(new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero), AuditActions.SignIn, "Шевченко Тарас", "Пароль + автентифікатор", "10.0.0.1");
        var audit = new RecordingAudit();
        var auditor = _world.As(_world.Admin, audit.Register);

        // The whole log leaves out its own reads (one per page shown), however many there were.
        var all = (await auditor.SendAsync(new ListAuditEntriesQuery())).Ok();
        Assert.Equal([AuditActions.DocumentCreated, AuditActions.SignIn], all.Items.Select(static e => e.Action));

        // The support code of an answer, in any case or as a whole traceparent, finds the entries of that request.
        var found = Assert.Single((await auditor.SendAsync(new ListAuditEntriesQuery { Search = Trace.ToUpperInvariant() })).Ok().Items);
        Assert.Equal((Trace, "Firefox/150.0"), (found.TraceId, found.UserAgent));
        Assert.Single((await auditor.SendAsync(new ListAuditEntriesQuery { Search = $"00-{Trace}-b7ad6b7169203331-01" })).Ok().Items);

        // Every read is audited as one of the log's own category, naming the filters but never the searched text.
        Assert.Equal(Enumerable.Repeat(AuditActions.AuditViewed, 3), audit.Actions());
        Assert.DoesNotContain(audit.Entries, static e => e.Details!.Contains(Trace, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, audit.Entries.Count(static e => e.Details!.Contains("пошук: так", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_read_of_one_organizations_trail_is_audited_in_it_too_unless_its_database_is_not_read()
    {
        var audit = new RecordingAudit();
        var administrator = _world.As(_world.Admin, audit.Register);

        // Every trail and the platform's own: only the platform's trail records the reads.
        (await administrator.SendAsync(new ListAuditEntriesQuery())).Ok();
        (await administrator.SendAsync(new ListAuditEntriesQuery { Trail = AuditLog.PlatformTrail })).Ok();
        Assert.Empty(ReadsInOrganizations());

        // One organization's trail: that trail records the read too, naming the reader, the trail and no searched text.
        (await administrator.SendAsync(new ListAuditEntriesQuery { Trail = _world.A.Code, Search = "Коваленко" })).Ok();
        var read = Assert.Single(ReadsInOrganizations());
        Assert.Equal((_world.Admin.Id, _world.Admin.Id.ToString()), (read.UserId, read.EntityId));
        Assert.StartsWith($"Журнал: {_world.A.Code};", read.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Коваленко", read.Details, StringComparison.Ordinal);

        // A suspended organization's database is not read: the platform's trail alone records the read of its entries.
        _world.Master.Organizations.Single(o => o.Id == _world.B.Id).Suspend();
        _world.Master.SaveChanges();
        (await administrator.SendAsync(new ListAuditEntriesQuery { Trail = _world.B.Code })).Ok();
        Assert.Single(ReadsInOrganizations());

        // The platform's trail has every read.
        Assert.Equal(Enumerable.Repeat(AuditActions.AuditViewed, 4), audit.Actions());

        List<AuditEntry> ReadsInOrganizations() => [.. _world.Db.AuditEntries.AsNoTracking().Where(static e => e.Action == AuditActions.AuditViewed)];
    }

    [Fact]
    public async Task Entries_of_the_same_moment_show_once_each_across_pages_and_a_far_page_is_refused()
    {
        var moment = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 5; i++)
        {
            Audit(moment, AuditActions.SignIn, $"Особа {i}", "Вхід", "10.0.0.1");
        }

        var auditor = _world.As(_world.Admin);
        List<string?> seen = [];
        for (var page = 1; page <= 5; page++)
        {
            seen.AddRange((await auditor.SendAsync(new ListAuditEntriesQuery { Page = page, PageSize = 1 })).Ok().Items.Select(static e => e.UserName));
        }

        Assert.Equal(5, seen.Distinct().Count());
        var far = await auditor.SendAsync(new ListAuditEntriesQuery { Page = 51, PageSize = 100 });
        Assert.Equal("page_too_far", far.Error?.Code);
    }

    [Fact]
    public async Task A_page_merged_from_the_platform_and_an_organization_is_read_whole_from_the_trail_of_each_entry()
    {
        // Review R5-12: the candidates of every trail are only identifiers and moments; the page's entries are read whole
        // (details, record of changes) from the trail each comes from, in the order of the log across the trails.
        AuditInBothTrails(6);
        var auditor = _world.As(_world.Admin);

        List<AuditEntryDto> seen = [];
        for (var page = 1; page <= 3; page++)
        {
            _sql.Clear();
            var read = (await auditor.SendAsync(new ListAuditEntriesQuery { Page = page, PageSize = 2, Action = AuditActions.SignIn })).Ok();
            Assert.Equal(6, read.TotalCount);
            Assert.Equal(2, read.Items.Count);
            seen.AddRange(read.Items);

            // What the SQL shows (review R5-Y08: the test must fail when candidates are read whole): every read of a
            // trail's candidates (LIMIT) selects neither the details nor the record of changes, and the entries are read
            // whole only by the identifiers of the page — once per trail at most, without a LIMIT.
            var reads = AuditReads();
            var tops = reads.Where(static c => c.Contains("LIMIT", StringComparison.Ordinal)).ToList();
            Assert.Equal(2, tops.Count);
            Assert.All(tops, static c =>
            {
                Assert.DoesNotContain(".changes", c, StringComparison.Ordinal);
                Assert.DoesNotContain(".details", c, StringComparison.Ordinal);
            });
            var whole = reads.Where(static c => c.Contains(".changes", StringComparison.Ordinal)).ToList();
            Assert.InRange(whole.Count, 1, 2);
            Assert.All(whole, static c =>
            {
                Assert.Matches(@"WHERE \w+\.id (= ANY|IN \()", c);
                Assert.DoesNotContain("LIMIT", c, StringComparison.Ordinal);
            });
        }

        Assert.Equal(["Особа 5", "Особа 4", "Особа 3", "Особа 2", "Особа 1", "Особа 0"], seen.Select(static e => e.UserName));
        Assert.All(seen, e =>
        {
            var number = e.UserName![^1..];
            Assert.Equal($"Запис {number}", e.Details);
            Assert.Equal(int.Parse(number, System.Globalization.CultureInfo.InvariantCulture) % 2 == 0 ? null : _world.A.Code, e.OrganizationCode);
            var change = Assert.Single(e.Changes);
            Assert.Equal(($"Було {number}", $"Стало {number}"), (change.Before!["Name"], change.After!["Name"]));
        });
    }

    [Fact]
    public async Task The_audit_log_is_merged_by_event_and_by_trail_across_pages_with_the_newest_of_each_first()
    {
        // Sign-ins: 0, 2 of the platform and 1, 3 of an organization; a later document of the organization and an earlier one of the platform.
        AuditInBothTrails(4);
        var start = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        _world.Master.AuditEntries.Add(new AuditEntry(start.AddHours(-1), AuditActions.DocumentCreated, null, "Рання", null, null, "Документ", "10.0.0.1"));
        _world.Master.SaveChanges();
        _world.Db.AuditEntries.Add(new AuditEntry(start.AddHours(1), AuditActions.DocumentCreated, null, "Пізня", null, null, "Документ", "10.0.0.1"));
        _world.Db.SaveChanges();

        Assert.Equal(["Особа 3", "Особа 2", "Особа 1", "Особа 0", "Пізня", "Рання"], await SortedAsync("event", descending: false));
        Assert.Equal(["Пізня", "Рання", "Особа 3", "Особа 2", "Особа 1", "Особа 0"], await SortedAsync("event", descending: true));
        Assert.Equal(["Особа 2", "Особа 0", "Рання", "Пізня", "Особа 3", "Особа 1"], await SortedAsync("trail", descending: false));
        Assert.Equal(["Пізня", "Особа 3", "Особа 1", "Особа 2", "Особа 0", "Рання"], await SortedAsync("trail", descending: true));

        // What cannot be merged is no order: the log stays newest first.
        Assert.Equal(["Пізня", "Особа 3", "Особа 2", "Особа 1", "Особа 0", "Рання"], await SortedAsync("user", descending: false));

        async Task<List<string?>> SortedAsync(string sortBy, bool descending)
        {
            List<string?> seen = [];
            for (var page = 1; page <= 3; page++)
            {
                var read = (await _world.As(_world.Admin).SendAsync(new ListAuditEntriesQuery { Page = page, PageSize = 2, SortBy = sortBy, Descending = descending })).Ok();
                seen.AddRange(read.Items.Select(static e => e.UserName));
            }

            return seen;
        }
    }

    [Fact]
    public async Task A_later_page_given_the_total_counts_no_trail_and_never_shows_fewer_entries_than_it_read()
    {
        // Review R5-12: the first page counts every trail that goes on past it; a later page given the total of the same
        // filters (KnownTotal, which the client keeps) counts none, and corrects the total only with what it read.
        AuditInBothTrails(12);
        var auditor = _world.As(_world.Admin);

        _sql.Clear();
        var first = (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 1, PageSize = 2, Action = AuditActions.SignIn })).Ok();
        Assert.Equal(12, first.TotalCount);
        Assert.Equal(2, Counts());

        // The first page counts even when given a total (it is how the client learns the current one).
        _sql.Clear();
        Assert.Equal(12, (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 1, PageSize = 2, Action = AuditActions.SignIn, KnownTotal = 50 })).Ok().TotalCount);
        Assert.Equal(2, Counts());

        _sql.Clear();
        var second = (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 2, PageSize = 2, Action = AuditActions.SignIn, KnownTotal = 12 })).Ok();
        Assert.Equal(["Особа 9", "Особа 8"], second.Items.Select(static e => e.UserName));
        Assert.Equal(12, second.TotalCount);
        Assert.Equal(0, Counts());

        // A total below what the page read (five of each trail) is raised to it, never shown smaller.
        Assert.Equal(10, (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 2, PageSize = 2, Action = AuditActions.SignIn, KnownTotal = 3 })).Ok().TotalCount);

        // A last page reads every trail to its end: the total is exact again, whatever the client held.
        _sql.Clear();
        var last = (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 6, PageSize = 2, Action = AuditActions.SignIn, KnownTotal = 99 })).Ok();
        Assert.Equal(["Особа 1", "Особа 0"], last.Items.Select(static e => e.UserName));
        Assert.Equal(12, last.TotalCount);
        Assert.Equal(0, Counts());

        // A later page opened without a total (an address typed or kept) counts as before.
        _sql.Clear();
        Assert.Equal(12, (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 2, PageSize = 2, Action = AuditActions.SignIn })).Ok().TotalCount);
        Assert.Equal(2, Counts());

        // A few entries need no count at all: the page's reads hold every one.
        _sql.Clear();
        Assert.Equal(12, (await auditor.SendAsync(new ListAuditEntriesQuery { Page = 1, PageSize = 100, Action = AuditActions.SignIn })).Ok().TotalCount);
        Assert.Equal(0, Counts());
    }

    [Fact]
    public async Task Only_a_holder_of_audit_view_reads_the_log()
    {
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.HrA).SendAsync(new ListAuditEntriesQuery())).Failure());
    }

    [Fact]
    public void A_seeded_role_name_is_shown_translated_but_a_custom_one_as_typed()
    {
        Assert.Equal("Працівник", StoredText.Display("Працівник"));
        Assert.Equal("Моя роль", StoredText.Display("Моя роль"));
    }

    /// <summary>
    /// Builds the data of a role.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The data.</returns>
    private static RoleFormDto Save(string code, string name, params string[] permissions) => new(code, name, null, permissions, IsLeadership: false);

    /// <summary>
    /// The reads of the audit trails (either database) recorded since the last <see cref="SqlRecorder.Clear"/>.
    /// </summary>
    /// <returns>The command texts.</returns>
    private List<string> AuditReads()
        => [.. _sql.Commands.Where(static c => c.Contains("FROM audit_entries", StringComparison.Ordinal) && c.TrimStart().StartsWith("SELECT", StringComparison.Ordinal))];

    /// <summary>
    /// How many counts of an audit trail were sent since the last <see cref="SqlRecorder.Clear"/>.
    /// </summary>
    /// <returns>The number of counts.</returns>
    private int Counts() => AuditReads().Count(static c => c.Contains("count(*)", StringComparison.Ordinal));

    /// <summary>
    /// Adds sign-ins a minute apart to the platform's trail (even numbers) and organization A's (odd ones), each with
    /// details and a record of changes naming its number.
    /// </summary>
    /// <param name="count">How many.</param>
    private void AuditInBothTrails(int count)
    {
        var start = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < count; i++)
        {
            var entry = new AuditEntry(start.AddMinutes(i), AuditActions.SignIn, null, $"Особа {i}", null, null, $"Запис {i}", "10.0.0.1");
            entry.RecordChanges($$"""[{"entity":"User","key":"{{i}}","state":"Modified","before":{"Name":"Було {{i}}"},"after":{"Name":"Стало {{i}}"},"changed":["Name"]}]""");
            if (i % 2 == 0)
            {
                _world.Master.AuditEntries.Add(entry);
            }
            else
            {
                _world.Db.AuditEntries.Add(entry);
            }
        }

        _world.Master.SaveChanges();
        _world.Db.SaveChanges();
    }

    /// <summary>
    /// Adds an entry to the audit log.
    /// </summary>
    /// <param name="at">The moment.</param>
    /// <param name="action">The event.</param>
    /// <param name="user">The user.</param>
    /// <param name="details">The details.</param>
    /// <param name="ip">The IP address.</param>
    private void Audit(DateTimeOffset at, string action, string user, string details, string ip)
    {
        _world.Db.AuditEntries.Add(new AuditEntry(at, action, null, user, null, null, details, ip));
        _world.Db.SaveChanges();
    }
}
