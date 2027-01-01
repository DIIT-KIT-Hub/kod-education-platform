using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The rule that somebody can always administer the platform (audit findings TEN-03, TEN-04): who counts as an
/// administrator, what a change takes away, what happens when an organization is silent, and that two changes at once
/// never both succeed; the operator's way back into a cabinet without an administrator; and the read of every
/// organization with the suspended ones (TEN-06), on which the erasure of an account nobody uses rests (DB-13).
/// </summary>
/// <param name="database">The test databases of the class: the master on PostgreSQL (the locks are taken there); the
/// organizations' databases stay in memory, one per organization, as in <see cref="ResilienceTests"/>, unless a test names
/// one of the server.</param>
public sealed class PlatformAdministratorsTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// A fixed moment.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The folder of the record of the erased accounts.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The database of the working organizations on PostgreSQL, for a test whose statements the memory does not know.
    /// </summary>
    private PostgresDatabase? _working;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task The_last_administrator_is_kept_and_one_of_two_may_go()
    {
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var (role, employee) = (await AddRoleAsync(world, SystemRoles.Administrator), await AddRoleAsync(world, "employee"));
        var first = await AddPersonAsync(world, a, "first@odc.test", [role]);

        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { first } }));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, Edit(a, first, [employee])));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, Edit(a, first, [])));
        Assert.Null(await CheckAsync(world, Edit(a, first, [employee, role])));

        var second = await AddPersonAsync(world, a, "second@odc.test", [role]);
        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { first } }));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { first, second } }));
    }

    [Fact]
    public async Task Whoever_cannot_sign_in_is_no_administrator_who_stays()
    {
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var role = await AddRoleAsync(world, SystemRoles.Administrator);
        var able = await AddPersonAsync(world, a, "able@odc.test", [role]);
        await AddPersonAsync(world, a, "blocked@odc.test", [role], change: static u => u.SetActive(false));
        await AddPersonAsync(world, a, "invited@odc.test", [role], change: static u => u.PasswordHash = null);

        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { able } }));
    }

    [Fact]
    public async Task An_individual_permission_counts_with_a_position_and_a_denial_takes_a_roles_away()
    {
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var (wide, employee) = (await AddRoleAsync(world, "deputy", Permissions.Administration.AllOrganizations), await AddRoleAsync(world, "employee"));
        var granted = await AddPersonAsync(world, a, "granted@odc.test", [employee], granted: true);

        // Neither a grant without a position nor a role whose permission is denied administers anything.
        await AddPersonAsync(world, a, "left@odc.test", [], granted: true);
        await AddPersonAsync(world, a, "denied@odc.test", [wide], denied: true);
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { granted } }));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, Edit(a, granted, [employee], granted: false)));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, Edit(a, granted, [employee], denied: true)));

        // The adjustments stay when the change does not touch them.
        Assert.Null(await CheckAsync(world, Edit(a, granted, [employee])));

        // The administrator's role grants everything whatever is denied.
        var role = await AddRoleAsync(world, SystemRoles.Administrator);
        await AddPersonAsync(world, a, "administrator@odc.test", [role], denied: true);
        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { granted } }));
    }

    [Fact]
    public async Task A_role_does_not_lose_the_permission_the_last_administrator_holds_by_it()
    {
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var (wide, other) = (await AddRoleAsync(world, "deputy", Permissions.Administration.AllOrganizations), await AddRoleAsync(world, "second", Permissions.Administration.AllOrganizations));
        await AddPersonAsync(world, a, "deputy@odc.test", [wide]);

        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { StrippedRole = wide }));
        Assert.Null(await CheckAsync(world, new() { StrippedRole = other }));
    }

    [Fact]
    public async Task Only_a_position_in_an_active_organization_administers()
    {
        var (a, b, asleep) = (Ready("A"), Ready("B"), Ready("ASLEEP"));
        asleep.Suspend();
        await using var world = await WorldAsync(a, b, asleep);
        var role = await AddRoleAsync(world, SystemRoles.Administrator);
        var here = await AddPersonAsync(world, a, "here@odc.test", [role]);
        await AddPersonAsync(world, asleep, "asleep@odc.test", [role]);

        // Audit finding TEN-04: the suspension of the organization all administrators work in locked everybody out.
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { SuspendedOrganization = a.Id }));
        Assert.Null(await CheckAsync(world, new() { SuspendedOrganization = b.Id }));
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { here } }));

        await AddPersonAsync(world, b, "there@odc.test", [role]);
        Assert.Null(await CheckAsync(world, new() { SuspendedOrganization = a.Id }));
    }

    [Fact]
    public async Task A_silent_organization_refuses_only_a_change_whose_answer_depends_on_it()
    {
        var (a, fails) = (Ready("A"), Ready("FAILS"));
        await using var world = await WorldAsync(a, fails);
        var (role, employee) = (await AddRoleAsync(world, SystemRoles.Administrator), await AddRoleAsync(world, "employee"));
        var first = await AddPersonAsync(world, a, "first@odc.test", [role]);
        var plain = await AddPersonAsync(world, a, "plain@odc.test", [employee]);

        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => CheckAsync(world, new() { Barred = new HashSet<Guid> { first } }));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => CheckAsync(world, Edit(a, first, [employee])));

        // Somebody who stays is seen in an organization that answers: the silent one decides nothing.
        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { plain } }));
        await AddPersonAsync(world, a, "second@odc.test", [role]);
        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { first } }));
    }

    [Fact]
    public async Task While_the_administrators_organization_is_silent_only_the_people_who_work_there_are_not_blocked()
    {
        var (a, fails) = (Ready("A"), Ready("FAILS"));
        await using var world = await WorldAsync(a, fails);
        await AddRoleAsync(world, SystemRoles.Administrator);
        var employee = await AddRoleAsync(world, "employee");
        var here = await AddPersonAsync(world, a, "here@odc.test", [employee]);
        var both = await AddPersonAsync(world, a, "both@odc.test", [employee]);
        await using (var scope = world.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.Memberships.Add(new Membership(both, fails.Id, Now));
            await master.SaveChangesAsync(Token);
        }

        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { here } }));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => CheckAsync(world, new() { Barred = new HashSet<Guid> { both } }));
    }

    [Fact]
    public async Task A_platform_nobody_administers_refuses_no_change()
    {
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var (role, employee) = (await AddRoleAsync(world, SystemRoles.Administrator), await AddRoleAsync(world, "employee"));
        await AddPersonAsync(world, a, "invited@odc.test", [role], change: static u => u.PasswordHash = null);
        var plain = await AddPersonAsync(world, a, "plain@odc.test", [employee]);

        Assert.Null(await CheckAsync(world, new() { Barred = new HashSet<Guid> { plain } }));
    }

    [Fact]
    public async Task Two_administrators_who_block_each_other_at_once_never_both_succeed()
    {
        // Two servers: each has a turn of its own, the lock of the master is what they share.
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var role = await AddRoleAsync(world, SystemRoles.Administrator);
        Guid[] both = [await AddPersonAsync(world, a, "first@odc.test", [role]), await AddPersonAsync(world, a, "second@odc.test", [role])];
        using var other = new PlatformAdministrators(world.GetRequiredService<IServiceScopeFactory>());
        PlatformAdministrators[] servers = [world.GetRequiredService<PlatformAdministrators>(), other];

        var outcomes = await Task.WhenAll(both.Select((id, server) => BlockAsync(world, servers[server], id)));

        Assert.Single(outcomes, static code => code is null);
        Assert.Single(outcomes, static code => code == PlatformAdministrators.LastAdministratorCode);
        await using var scope = world.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.CountAsync(static u => u.IsActive, Token));
    }

    [Fact]
    public async Task A_change_that_waits_in_vain_gets_no_hold_and_the_next_one_does()
    {
        await using var world = await WorldAsync(Ready("A"));
        using var other = new PlatformAdministrators(world.GetRequiredService<IServiceScopeFactory>());
        var administrators = world.GetRequiredService<PlatformAdministrators>();

        await using (var held = await administrators.HoldAsync(Token))
        {
            Assert.NotNull(held);
            Assert.Null(await administrators.HoldAsync(TimeSpan.FromMilliseconds(100), Token));
            Assert.Null(await other.HoldAsync(TimeSpan.FromMilliseconds(100), Token));
        }

        await using var next = await other.HoldAsync(Token);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task The_operator_makes_an_existing_account_an_administrator_beside_its_positions()
    {
        var (a, b) = (Ready("A"), Ready("B"));
        await using var world = await WorldAsync(a, b);
        var (role, employee) = (await AddRoleAsync(world, SystemRoles.Administrator), await AddRoleAsync(world, "employee"));
        var id = await AddPersonAsync(world, b, "person@odc.test", [employee], change: static u => u.SetActive(false));
        var grants = world.GetRequiredService<AdministratorGrants>();

        // Without the confirmation it only says what it would do.
        var asked = await grants.GrantAsync(" Person@odc.test ", confirmed: false, Token);
        Assert.Null(asked.Refusal);
        Assert.Equal(2, asked.Steps.Count);
        Assert.Contains(" of B ", asked.Steps[0], StringComparison.Ordinal);
        Assert.Equal([employee], await RolesOfAsync(world, b, id));

        var done = await grants.GrantAsync("person@odc.test", confirmed: true, Token);
        Assert.Null(done.Refusal);
        Assert.Equal(new[] { employee, role }.Order(), (await RolesOfAsync(world, b, id)).Order());
        Assert.Empty(await RolesOfAsync(world, a, id));
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        Assert.True((await master.Users.SingleAsync(u => u.Id == id, Token)).IsActive);
        Assert.True(await master.Memberships.AnyAsync(m => m.UserId == id && m.OrganizationId == b.Id, Token));
        var entries = await master.AuditEntries.Where(static e => e.Action == AuditActions.AdministratorGranted).ToListAsync(Token);
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, static e => e.Details!.StartsWith("[B] ", StringComparison.Ordinal));

        // The platform has its administrator again, so the rule keeps them; a second run changes nothing.
        Assert.Equal(PlatformAdministrators.LastAdministratorCode, await CheckAsync(world, new() { Barred = new HashSet<Guid> { id } }));
        Assert.Empty((await grants.GrantAsync("person@odc.test", confirmed: true, Token)).Steps);
    }

    [Fact]
    public async Task Whoever_read_the_account_before_the_operator_made_it_an_administrator_cannot_block_it()
    {
        // Review R2-D05: an active account kept its concurrency stamp, so an import that had read it before the grant
        // blocked the administrator just made.
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        await AddRoleAsync(world, SystemRoles.Administrator);
        var id = await AddPersonAsync(world, a, "person@odc.test", [await AddRoleAsync(world, "employee")]);
        await using var reader = world.CreateAsyncScope();
        var import = reader.ServiceProvider.GetRequiredService<MasterDbContext>();
        var read = await import.Users.SingleAsync(u => u.Id == id, Token);

        var done = await world.GetRequiredService<AdministratorGrants>().GrantAsync("person@odc.test", confirmed: true, Token);
        Assert.Null(done.Refusal);
        Assert.Single(done.Steps);

        read.SetActive(false);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => import.SaveChangesAsync(Token));
        await using var scope = world.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.SingleAsync(u => u.Id == id, Token)).IsActive);
    }

    [Fact]
    public async Task An_account_blocked_while_the_operator_makes_it_an_administrator_ends_unblocked()
    {
        // Review R2-D05, the other order: the change that blocks the account is committed after the grant read it.
        var a = Ready("A");
        await using var world = await WorldAsync(a);
        var role = await AddRoleAsync(world, SystemRoles.Administrator);
        var id = await AddPersonAsync(world, a, "person@odc.test", [await AddRoleAsync(world, "employee")]);
        AdministratorGrant done;
        await using (var writer = world.CreateAsyncScope())
        {
            var import = writer.ServiceProvider.GetRequiredService<MasterDbContext>();
            await using var transaction = await import.Database.BeginTransactionAsync(Token);
            var user = await import.Users.SingleAsync(u => u.Id == id, Token);
            user.SetActive(false);
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            await import.SaveChangesAsync(Token);

            // The grant reads the account as it was; once its position is written, it only has the account left to save.
            var granting = world.GetRequiredService<AdministratorGrants>().GrantAsync("person@odc.test", confirmed: true, Token);
            await Eventually.UntilAsync(async () => (await RolesOfAsync(world, a, id)).Contains(role), TimeSpan.FromSeconds(30), "the position of the new administrator");
            await transaction.CommitAsync(Token);
            done = await granting;
        }

        Assert.Null(done.Refusal);
        Assert.Equal(2, done.Steps.Count);
        Assert.StartsWith("Another change blocked the account", done.Steps[1], StringComparison.Ordinal);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        Assert.True((await master.Users.SingleAsync(u => u.Id == id, Token)).IsActive);

        // The entries of the attempt that lost are written once, by the one that was saved.
        Assert.Equal(2, await master.AuditEntries.CountAsync(static e => e.Action == AuditActions.AdministratorGranted, Token));
    }

    [Fact]
    public async Task The_operator_is_told_why_nobody_can_be_made_an_administrator()
    {
        var asleep = Ready("ASLEEP");
        asleep.Suspend();
        await using var world = await WorldAsync(asleep);
        await AddRoleAsync(world, SystemRoles.Administrator);
        await AddPersonAsync(world, asleep, "person@odc.test", []);
        var grants = world.GetRequiredService<AdministratorGrants>();

        Assert.StartsWith("No account has this address", (await grants.GrantAsync("nobody@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("No account has this address", (await grants.GrantAsync("not an address", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
        Assert.Contains("Resume one of these first: ASLEEP", (await grants.GrantAsync("person@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_operator_erases_the_personal_data_of_an_account_nobody_uses()
    {
        // Audit DB-13: the number, the phone, the photo and the address of somebody who left stayed for ever, in the master
        // and in every organization's copy, a suspended one's too.
        await using var working = new PostgresDatabase();
        await working.InitializeAsync();
        working.Reset();
        _working = working;
        var (a, asleep) = (Ready("A"), Asleep());
        await using var world = await WorldAsync(a, asleep);
        var photo = Guid.CreateVersion7();
        var id = await AddPersonAsync(world, a, "gone@odc.test", [], change: user =>
        {
            user.UpdatePersonalData("Петренко", "Олена", "Іванівна", "+380501112233");
            user.SetTaxNumber(TestTaxNumbers.Next());
            user.SetActive(false);
        });
        await using (var scope = world.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var user = await master.Users.SingleAsync(u => u.Id == id, Token);
            master.MediaFiles.Add(new MediaFile(photo, MediaPurpose.Avatar, id, 10, 320, 320));
            master.UserTokens.Add(new() { UserId = id, LoginProvider = "test", Name = "AuthenticatorKey", Value = "secret" });
            await master.SaveChangesAsync(Token);
            user.SetPhoto(photo);
            await master.SaveChangesAsync(Token);
            await using var own = new OrganizationDbContext(database.OrganizationOptions);
            own.Members.Add(new Member(MemberProfile.Of(user)));
            await own.SaveChangesAsync(Token);
        }

        var erasure = world.GetRequiredService<AccountAnonymization>();
        var asked = await erasure.AnonymizeAsync("gone@odc.test", confirmed: false, Token);
        Assert.Null(asked.Refusal);
        Assert.Contains(asked.Steps, static s => s.Contains("A, ASLEEP", StringComparison.Ordinal));
        await using (var scope = world.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AnyAsync(static u => u.Email == "gone@odc.test", Token));
        }

        Assert.Null((await erasure.AnonymizeAsync(" Gone@odc.test ", confirmed: true, Token)).Refusal);

        await using var after = world.CreateAsyncScope();
        var saved = after.ServiceProvider.GetRequiredService<MasterDbContext>();
        var account = await saved.Users.SingleAsync(u => u.Id == id, Token);
        Assert.Equal(($"{id:N}@anonymized.invalid", "Знеособлений користувач"), (account.Email, account.FullName));
        Assert.Equal(account.Email!.ToUpperInvariant(), account.NormalizedEmail);
        Assert.Null(account.PhoneNumber);
        Assert.Null(account.TaxNumber);
        Assert.Null(account.PhotoId);
        Assert.Null(account.PasswordHash);
        Assert.False(account.IsActive);
        Assert.False(await saved.MediaFiles.AnyAsync(Token));
        Assert.False(await saved.UserTokens.AnyAsync(Token));
        Assert.Equal([photo], world.GetRequiredService<Images>().Deleted);

        // What the modules keep about the person goes in every organization, a suspended one's too.
        Assert.Equal([id, id], world.GetRequiredService<RecordingTraces>().Forgotten);

        // Every copy follows; the entries say who was erased by the identifier alone.
        await using var suspended = new OrganizationDbContext(database.OrganizationOptions);
        var copies = (await world.GetRequiredService<OrganizationScopes>().RunAsync(a, static services => services.GetRequiredService<OrganizationDbContext>().Members.ToListAsync(Token)))
            .Concat(await suspended.Members.ToListAsync(Token));
        Assert.All(copies, copy =>
        {
            Assert.Equal((account.Email, account.FullName), (copy.Email, copy.FullName));
            Assert.Null(copy.PhoneNumber);
            Assert.Null(copy.PhotoId);
        });
        var entry = await saved.AuditEntries.SingleAsync(static e => e.Action == AuditActions.AccountAnonymized, Token);
        Assert.Equal(id.ToString(), entry.EntityId);
        Assert.DoesNotContain("gone@", entry.Details + entry.Changes, StringComparison.Ordinal);

        // A backup of before the erasure does not know of it: the record outside the database does (review R5-C03).
        Assert.Equal([id], (await world.GetRequiredService<ErasureLedger>().ReadAsync(Token)).Accounts);
        Assert.Equal(0, await erasure.EraseAgainAsync([id], Token));
        Assert.StartsWith("No account has this address", (await erasure.AnonymizeAsync("gone@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_in_use_is_never_erased()
    {
        var (a, asleep) = (Ready("A"), Asleep());
        await using var world = await WorldAsync(a, asleep);
        var employee = await AddRoleAsync(world, "employee");
        await AddPersonAsync(world, a, "active@odc.test", []);
        await AddPersonAsync(world, a, "placed@odc.test", [employee], change: static u => u.SetActive(false));
        var there = await AddPersonAsync(world, a, "asleep@odc.test", [], change: static u => u.SetActive(false));
        await using (var own = new OrganizationDbContext(database.OrganizationOptions))
        {
            var unit = new OrganizationUnit("ASLEEP", "Сплячий", Guid.NewGuid(), null);
            var member = new Member(new MemberProfile(there, "asleep@odc.test", "Тест", "Тест", null, null, null, false, false, null));
            member.SetPositions([(unit.Id, employee, null, true)]);
            own.OrganizationUnits.Add(unit);
            own.Members.Add(member);
            await own.SaveChangesAsync(Token);
        }

        var erasure = world.GetRequiredService<AccountAnonymization>();
        Assert.Contains("is active", (await erasure.AnonymizeAsync("active@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
        Assert.Contains("a position in A:", (await erasure.AnonymizeAsync("placed@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
        Assert.Contains("a position in ASLEEP:", (await erasure.AnonymizeAsync("asleep@odc.test", confirmed: true, Token)).Refusal, StringComparison.Ordinal);
        await using var scope = world.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AnyAsync(static u => u.LastName == "Знеособлений", Token));
    }

    [Fact]
    public async Task A_decision_on_what_all_organizations_share_reads_a_suspended_one_too_or_fails()
    {
        // The suspended organization's database is the one of the tests' server, read as its owner.
        var asleep = Asleep();
        await using (var world = await WorldAsync(Ready("A"), asleep))
        {
            await using (var db = new OrganizationDbContext(database.OrganizationOptions))
            {
                db.OrganizationUnits.Add(new OrganizationUnit("ASLEEP", "Сплячий", Guid.NewGuid(), null));
                await db.SaveChangesAsync(Token);
            }

            await using var scope = world.CreateAsyncScope();
            var across = scope.ServiceProvider.GetRequiredService<IAcrossOrganizations>();
            var units = await across.ReadEveryEvenSuspendedAsync(static db => db.OrganizationUnits.CountAsync(Token), Token);
            Assert.Equal([("A", 0), ("ASLEEP", 1)], units.Select(static u => (u.Organization.Code, u.Value)));
            Assert.Equal(["A"], (await across.ReadEveryCompleteAsync(static db => db.OrganizationUnits.CountAsync(Token), Token)).Select(static u => u.Organization.Code));
        }

        // A suspended one whose database is gone decides nothing.
        var gone = Ready("GONE");
        gone.Suspend();
        await using var broken = await WorldAsync(Ready("A"), gone);
        await using var second = broken.CreateAsyncScope();
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() =>
            second.ServiceProvider.GetRequiredService<IAcrossOrganizations>().ReadEveryEvenSuspendedAsync(static db => db.OrganizationUnits.CountAsync(Token), Token));
    }

    /// <summary>
    /// An active organization with the latest schema.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The organization.</returns>
    private static Organization Ready(string code)
    {
        var organization = new Organization(Guid.NewGuid(), code, code, "odc_no_such_" + Guid.NewGuid().ToString("N"));
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), Now);
        return organization;
    }

    /// <summary>
    /// The change of what one person holds in an organization.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="person">The person.</param>
    /// <param name="roles">The roles of the new positions.</param>
    /// <param name="granted">The individual grant after the change (null: untouched).</param>
    /// <param name="denied">The individual denial after the change (null: untouched).</param>
    /// <returns>The change.</returns>
    private static AdministratorsChange Edit(Organization organization, Guid person, Guid[] roles, bool? granted = null, bool? denied = null)
        => new() { Organization = organization.Id, People = new Dictionary<Guid, StaffAfterChange> { [person] = new(roles, granted, denied) } };

    /// <summary>
    /// Asks the rule about a change.
    /// </summary>
    /// <param name="world">The services.</param>
    /// <param name="change">The change.</param>
    /// <returns>The code of the refusal, or <see langword="null"/>.</returns>
    private static async Task<string?> CheckAsync(ServiceProvider world, AdministratorsChange change)
    {
        await using var hold = await world.GetRequiredService<PlatformAdministrators>().HoldAsync(Token);
        return (await hold!.CheckAsync(change, Token)).Error?.Code;
    }

    /// <summary>
    /// Blocks an account as the administration does: held, checked, saved.
    /// </summary>
    /// <param name="world">The services.</param>
    /// <param name="server">The rule of one server.</param>
    /// <param name="id">The account.</param>
    /// <returns>The code of the refusal, or <see langword="null"/>.</returns>
    private static async Task<string?> BlockAsync(ServiceProvider world, PlatformAdministrators server, Guid id)
    {
        await using var hold = await server.HoldAsync(Token);
        if ((await hold!.CheckAsync(new() { Barred = new HashSet<Guid> { id } }, Token)).Error is { } refused)
        {
            return refused.Code;
        }

        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        (await master.Users.SingleAsync(u => u.Id == id, Token)).SetActive(false);
        await master.SaveChangesAsync(Token);
        return null;
    }

    /// <summary>
    /// Adds a role.
    /// </summary>
    /// <param name="world">The services.</param>
    /// <param name="code">The code.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The role.</returns>
    private static async Task<Guid> AddRoleAsync(ServiceProvider world, string code, params string[] permissions)
    {
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var role = new Role(code, code, null, isSystem: false);
        role.SetPermissions(permissions);
        master.Roles.Add(role);
        await master.SaveChangesAsync(Token);
        return role.Id;
    }

    /// <summary>
    /// The roles of a person's positions in an organization.
    /// </summary>
    /// <param name="world">The services.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="person">The person.</param>
    /// <returns>The roles.</returns>
    private static Task<List<Guid>> RolesOfAsync(ServiceProvider world, Organization organization, Guid person)
        => world.GetRequiredService<OrganizationScopes>().RunAsync(
            organization,
            services => services.GetRequiredService<OrganizationDbContext>().StaffPositions.Where(p => p.UserId == person).Select(static p => p.RoleId).ToListAsync(Token));

    /// <summary>
    /// Adds a person who can sign in, with positions and adjustments in an organization.
    /// </summary>
    /// <param name="world">The services.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="email">The address.</param>
    /// <param name="roles">The roles of the positions, a unit each.</param>
    /// <param name="granted">Whether the permission is granted individually.</param>
    /// <param name="denied">Whether it is denied individually.</param>
    /// <param name="change">Changes the account before it is saved.</param>
    /// <returns>The person.</returns>
    private static async Task<Guid> AddPersonAsync(
        ServiceProvider world,
        Organization organization,
        string email,
        Guid[] roles,
        bool granted = false,
        bool denied = false,
        Action<User>? change = null)
    {
        var user = new User(email, "Тест", email, null) { NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "hash" };
        change?.Invoke(user);
        await using (var scope = world.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.Users.Add(user);
            if (roles.Length > 0)
            {
                master.Memberships.Add(new Membership(user.Id, organization.Id, Now));
            }

            await master.SaveChangesAsync(Token);
        }

        await world.GetRequiredService<OrganizationScopes>().RunAsync(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            var member = new Member(MemberProfile.Of(user));
            member.SetPositions(roles.Select(static (role, index) => (Guid.NewGuid(), role, (string?)null, index == 0)));
            member.SetPermissionOverrides(
                granted ? [Permissions.Administration.AllOrganizations] : [],
                denied ? [Permissions.Administration.AllOrganizations] : []);
            db.Members.Add(member);
            await db.SaveChangesAsync(Token);
        });
        return user.Id;
    }

    /// <summary>
    /// A suspended organization whose database is the one of the tests' server.
    /// </summary>
    /// <returns>The organization.</returns>
    private Organization Asleep()
    {
        var organization = new Organization(Guid.NewGuid(), "ASLEEP", "ASLEEP", new Npgsql.NpgsqlConnectionStringBuilder(OrganizationConnection()).Database!);
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), Now);
        organization.Suspend();
        return organization;
    }

    /// <summary>
    /// The connection of the organizations' test database.
    /// </summary>
    /// <returns>The connection string.</returns>
    private string OrganizationConnection()
    {
        using var db = new OrganizationDbContext(database.OrganizationOptions);
        return db.Database.GetConnectionString()!;
    }

    /// <summary>
    /// The services of the rule with the given registry: the master on PostgreSQL (emptied first), the organizations'
    /// databases in memory ("FAILS" is down); the suspended ones are read on the tests' server.
    /// </summary>
    /// <param name="organizations">The registry.</param>
    /// <returns>The services.</returns>
    private async Task<ServiceProvider> WorldAsync(params Organization[] organizations)
    {
        database.Reset();
        string connection;
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            connection = master.Database.GetConnectionString()!;
        }

        // The suspended organization of the tests has no roles of its own: its database is named as such (audit DB-01).
        var settings = new OrganizationOptions { DatabasesWithoutRoles = { new Npgsql.NpgsqlConnectionStringBuilder(OrganizationConnection()).Database! } };
        var services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .AddScoped(provider => provider.GetRequiredService<OrganizationContext>().Require() is { Code: not "FAILS" } organization
                ? new OrganizationDbContext(_working?.OrganizationOptions ?? new DbContextOptionsBuilder<OrganizationDbContext>().UseInMemoryDatabase(organization.DatabaseName).ReplaceService<IModelCustomizer, InMemoryModel>().Options)
                : throw new InvalidOperationException("The database of the organization is down."))
            .AddScoped<OrganizationContext>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<OrganizationScopes>()
            .AddSingleton<AccessCache>()
            .AddScoped<Memberships>()
            .AddScoped<Workplaces>()
            .AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()))
            .AddSingleton(provider => new OrganizationDatabases(connection, provider.GetRequiredService<OrganizationSecrets>(), Options.Create(settings)))
            .AddSingleton<OrganizationDatabaseAdmin>()
            .AddScoped<IAcrossOrganizations, AcrossOrganizations>()
            .AddSingleton<PlatformAdministrators>()
            .AddSingleton<AdministratorGrants>()
            .AddSingleton<Images>()
            .AddSingleton<IMediaStorage>(static provider => provider.GetRequiredService<Images>())
            .AddSingleton(new AuditAnchors(Path.Combine(_folder.Path, "chain")))
            .AddSingleton<AuditChainKeys>()
            .AddSingleton(provider => new ErasureLedger(
                Path.Combine(_folder.Path, ErasureLedger.FileName),
                provider.GetRequiredService<AuditChainKeys>(),
                provider.GetRequiredService<IServiceScopeFactory>(),
                TimeProvider.System))
            .AddSingleton<RecordingTraces>()
            .AddSingleton<IMemberTraces>(static provider => provider.GetRequiredService<RecordingTraces>())
            .AddSingleton<AccountAnonymization>()
            .BuildServiceProvider();
        services.GetRequiredService<AuditChainKeys>().Use(new AuditChainKey(new byte[32]));
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            db.Organizations.AddRange(organizations);
            await db.SaveChangesAsync(Token);
        }

        return services;
    }

    /// <summary>
    /// Image files that only remember what was deleted.
    /// </summary>
    private sealed class Images : IMediaStorage
    {
        /// <summary>
        /// Gets the images deleted.
        /// </summary>
        public List<Guid> Deleted { get; } = [];

        /// <inheritdoc />
        public Task SaveAsync(Guid id, ProcessedImage image, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<Stream?> OpenReadAsync(Guid id, bool thumbnail, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);

        /// <inheritdoc />
        public void Delete(Guid id) => Deleted.Add(id);

        /// <inheritdoc />
        public IAsyncEnumerable<ListedImage> ListAsync(Guid? after, CancellationToken cancellationToken) => AsyncEnumerable.Empty<ListedImage>();
    }
}
