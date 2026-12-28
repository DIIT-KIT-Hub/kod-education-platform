using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Modules.Organizations.Organizations.Queries.GetOrganization;
using ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Organizations;

/// <summary>
/// The life of an organization and what keeps its data apart: PostgreSQL roles of its own (nobody else may connect, the
/// application role has no DDL), creation, suspension, resumption and deletion by a platform administrator, files
/// encrypted in its own folder, and a backup that restores one organization without touching another.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class OrganizationLifecycleTests(OdcApplication app)
{
    [Fact]
    public async Task Every_organization_database_has_roles_of_its_own_and_nobody_else_may_connect()
    {
        app.RequireServer();
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var databases = app.Services.GetRequiredService<OrganizationDatabases>();
        var org = (await registry.FindByCodeAsync("ORG", TestContext.Current.CancellationToken))!;
        var fund = (await registry.FindByCodeAsync("FUND", TestContext.Current.CancellationToken))!;

        await using (var connection = new NpgsqlConnection(app.AdministrationConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            Assert.Equal(OrganizationDatabases.OwnerRole(fund.DatabaseName), await ScalarAsync<string>(connection, "SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = @a", fund.DatabaseName));
            Assert.True(await ScalarAsync<bool>(connection, "SELECT has_database_privilege(@a, @b, 'CONNECT')", OrganizationDatabases.AppRole(fund.DatabaseName), fund.DatabaseName));
            Assert.False(await ScalarAsync<bool>(connection, "SELECT has_database_privilege(@a, @b, 'CONNECT')", OrganizationDatabases.AppRole(org.DatabaseName), fund.DatabaseName));
            Assert.False(await ScalarAsync<bool>(connection, "SELECT has_database_privilege('public', @a, 'CONNECT')", fund.DatabaseName));
            Assert.False(await ScalarAsync<bool>(
                connection,
                "SELECT bool_or(rolsuper OR rolcreatedb OR rolcreaterole OR rolbypassrls OR rolreplication) FROM pg_roles WHERE rolname IN (@a, @b)",
                OrganizationDatabases.AppRole(fund.DatabaseName),
                OrganizationDatabases.OwnerRole(fund.DatabaseName)));

            // The administration account is a member of both roles: it ends the application role's connections and drops
            // the database without being a superuser.
            Assert.True(await ScalarAsync<bool>(connection, "SELECT pg_has_role(current_user, @a, 'USAGE') AND pg_has_role(current_user, @b, 'USAGE')", OrganizationDatabases.AppRole(fund.DatabaseName), OrganizationDatabases.OwnerRole(fund.DatabaseName)));
        }

        // The first organization's role, its password and all, opens nothing of the fund.
        var foreign = new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(org)) { Database = fund.DatabaseName, Pooling = false };
        await using (var intruder = new NpgsqlConnection(foreign.ConnectionString))
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => intruder.OpenAsync(TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        // The application role reads and writes data but changes no schema.
        await using var own = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(fund)) { Pooling = false }.ConnectionString);
        await own.OpenAsync(TestContext.Current.CancellationToken);
        Assert.True(await ScalarAsync<long>(own, "SELECT count(*) FROM organization_units") > 0);
        await using var create = new NpgsqlCommand("CREATE TABLE intruder (x int)", own);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);

        // Its audit trail is append-only for the application role.
        Assert.True(await ScalarAsync<bool>(own, "SELECT has_table_privilege(current_user, 'audit_entries', 'INSERT') AND has_table_privilege(current_user, 'audit_entries', 'SELECT')"));
        await using var erase = new NpgsqlCommand("DELETE FROM audit_entries", own);
        var kept = await Assert.ThrowsAsync<PostgresException>(() => erase.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, kept.SqlState);
        await using var rewrite = new NpgsqlCommand("UPDATE audit_entries SET details = 'x'", own);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => rewrite.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState);

        // Its migrations' history only read (review R5-07): a forged or a deleted migration would keep the organization
        // from the next start.
        Assert.True(await ScalarAsync<long>(own, "SELECT count(*) FROM \"__EFMigrationsHistory\"") > 0);
        await using var forge = new NpgsqlCommand("INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_Forged', '99.0.0')", own);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => forge.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState);
        await using var forget = new NpgsqlCommand("DELETE FROM \"__EFMigrationsHistory\"", own);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => forget.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState);

        // The host serves the master as its application role (<master>_app, review R5-Q05), not as the owner of the tables.
        await using var scope = app.Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var masterAccounts = app.Services.GetRequiredService<MasterDatabase>();
        Assert.True(masterAccounts.SeparateRole);
        Assert.Equal(
            MasterDatabase.ApplicationRoleOf(master.Database.GetDbConnection().Database),
            await master.Database.SqlQueryRaw<string>("SELECT current_user::text AS \"Value\"").SingleAsync(TestContext.Current.CancellationToken));
        Assert.False(await ScalarAsync<bool>(own, "SELECT has_database_privilege(@a, current_database(), 'CONNECT')", masterAccounts.ApplicationRole));

        // The platform's trail is append-only for it: the privileges are revoked, and the trigger refuses even the owner.
        master.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.SignIn, null, "Тест", null, null, "Незмінний запис", null));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
        foreach (var statement in (string[])["UPDATE audit_entries SET details = 'x'", "DELETE FROM audit_entries", "TRUNCATE audit_entries"])
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => master.Database.ExecuteSqlRawAsync(statement, TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        Assert.True(await master.AuditEntries.AnyAsync(static e => e.Details == "Незмінний запис", TestContext.Current.CancellationToken));

        // Not even the owner removes an entry of an organization's trail, and what the owner writes past the application
        // shows in the chain (the export of an archive itself: AuditArchiveTests, AuditChainTests).
        var cut = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-30), TimeSpan.Zero);
        var trails = app.Services.GetRequiredService<AuditTrails>();
        Assert.True((await trails.VerifyAsync(fund, full: true, byOperator: false, TestContext.Current.CancellationToken)).IsWhole);

        // An entry of today stands in the fund's chain, whichever tests ran before this one.
        await app.InScopeAsync(async services =>
        {
            await services.GetRequiredService<OrganizationScopes>().RunAsync(fund, async inside =>
            {
                var db = inside.GetRequiredService<OrganizationDbContext>();
                db.AuditEntries.Add(new AuditEntry(DateTimeOffset.UtcNow, AuditActions.SignIn, null, "Тест", null, null, "Сьогоднішній запис", null));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            });
            return true;
        });
        await using (var owner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(fund)) { Pooling = false }.ConnectionString))
        {
            await owner.OpenAsync(TestContext.Current.CancellationToken);
            await using var old = new NpgsqlCommand("INSERT INTO audit_entries (id, occurred_at, action, details) VALUES (gen_random_uuid(), now() - interval '1 year', 'users.created', 'Давній запис')", owner);
            await old.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await using var remove = new NpgsqlCommand("DELETE FROM audit_entries WHERE details = 'Давній запис'", owner);
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => remove.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState);
        }

        // The owner's entry is outside the chain: the verification names it, and the archive takes nothing of a broken
        // trail until the operator accepts the trail as it is (the entries outside the chain go into it).
        var key = await app.Services.GetRequiredService<AuditChainKeys>().GetAsync(TestContext.Current.CancellationToken);
        var trail = AuditChain.TrailOf(fund.Id);
        await using (var reader = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(fund)) { Pooling = false }.ConnectionString))
        {
            await reader.OpenAsync(TestContext.Current.CancellationToken);
            var broken = await AuditChain.VerifyAsync(reader, key, trail, app.Services.GetRequiredService<AuditAnchors>().Read(trail, key.Id), full: true, TestContext.Current.CancellationToken);
            Assert.Contains("outside the chain", Assert.Single(broken.Breaks), StringComparison.Ordinal);
        }

        var archives = app.Services.GetRequiredService<AuditArchives>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => archives.ArchiveAsync(fund, cut, TestContext.Current.CancellationToken));
        var (accepted, adopted, _, _) = await trails.AcceptAsync(fund, TestContext.Current.CancellationToken);
        Assert.False(accepted.IsWhole);
        Assert.Equal(1, adopted);

        // The accepted entry stands at the end of the chain, after today's entries: the archive takes the chain's prefix of
        // old entries only, so it keeps that entry until the entries linked before it may go too (nothing is lost, nothing
        // archived out of order), and the chain stays whole.
        var before = await ScalarAsync<long>(own, "SELECT count(*) FROM audit_entries");
        var archive = await archives.ArchiveAsync(fund, cut, TestContext.Current.CancellationToken);
        Assert.Equal(0, archive.Count);
        Assert.Null(archive.File);
        Assert.Equal(before, await ScalarAsync<long>(own, "SELECT count(*) FROM audit_entries"));
        Assert.Equal(1, await ScalarAsync<long>(own, "SELECT count(*) FROM audit_entries WHERE details = 'Давній запис'"));

        var after = await trails.VerifyAsync(fund, full: true, byOperator: false, TestContext.Current.CancellationToken);
        Assert.True(after.IsWhole, after.Describe());
    }

    [Fact]
    public async Task A_new_organization_does_not_take_over_roles_that_exist_and_a_lost_database_is_not_created_again()
    {
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var databases = app.Services.GetRequiredService<OrganizationDatabases>();
        var code = $"X{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var owner = OrganizationDatabases.OwnerRole(databases.NameFor(code));
        await using var connection = new NpgsqlConnection(app.AdministrationConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var squat = new NpgsqlCommand($"CREATE ROLE \"{owner}\" NOLOGIN", connection))
        {
            await squat.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        try
        {
            var types = await admin.GetAsync<JsonElement>("/api/v1/unit-types");
            var type = (types.ValueKind == JsonValueKind.Array ? types : types.GetProperty("items")).EnumerateArray().First(static t => t.GetProperty("isOrganization").GetBoolean());
            using var refused = await admin.PostAsync(
                "/api/v1/organization-units",
                new { code, name = $"Тестова організація {code}", shortName = (string?)null, typeId = type.GetProperty("id").GetGuid(), parentId = (Guid?)null, sortOrder = 90, isActive = true });
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.DoesNotContain(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Code == code);
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_roles WHERE rolname = @a", owner));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP ROLE IF EXISTS \"{owner}\"", connection);
            await drop.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        // The repair at a start never creates a missing database again (an empty one would hide the lost data).
        var lost = new Organization(Guid.CreateVersion7(), code, "Без бази", databases.NameFor(code));
        var secrets = app.Services.GetRequiredService<OrganizationSecrets>();
        lost.BeginCreation(
            secrets.ProtectPassword(lost.Id, $"owner-{Guid.NewGuid():N}"),
            secrets.ProtectPassword(lost.Id, $"app-{Guid.NewGuid():N}"),
            app.Services.GetRequiredService<FileKeys>().NewFor(lost.Id));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() => app.Services.GetRequiredService<OrganizationDatabaseAdmin>().RepairAsync(lost, TestContext.Current.CancellationToken));
        Assert.Contains("missing", missing.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_database WHERE datname = @a", lost.DatabaseName));
    }

    [Fact]
    public async Task A_database_a_newer_version_migrated_is_not_migrated_by_an_older_one()
    {
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, _) = await CreateOrganizationAsync(admin);
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        registry.Invalidate();
        var organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;
        const string Later = "29991231000000_FromANewerVersion";

        // A newer version of the cabinet ran here, then the operator went back to this one.
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(app.Services.GetRequiredService<OrganizationDatabases>().OwnerConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var newer = new NpgsqlCommand($"INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('{Later}', '99.0.0')", connection))
        {
            await newer.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        try
        {
            var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => app.Services.GetRequiredService<OrganizationDatabaseAdmin>().MigrateAsync(organization, TestContext.Current.CancellationToken));
            Assert.Contains(Later, stopped.Message, StringComparison.Ordinal);
            Assert.Contains(organization.DatabaseName, stopped.Message, StringComparison.Ordinal);
        }
        finally
        {
            await using var forget = new NpgsqlCommand($"DELETE FROM \"__EFMigrationsHistory\" WHERE migration_id = '{Later}'", connection);
            await forget.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(organization.SchemaVersion, await app.Services.GetRequiredService<OrganizationDatabaseAdmin>().MigrateAsync(organization, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_health_endpoints_answer_without_a_sign_in()
    {
        app.RequireServer();
        using var anonymous = app.CreateApiClient();
        using var live = await anonymous.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var ready = await anonymous.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        var state = await ready.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(state is "Healthy" or "Degraded", state);
    }

    [Fact]
    public async Task A_platform_administrator_creates_suspends_resumes_and_deletes_an_organization()
    {
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        await AddUnitAsync(admin, code, id, $"D{Guid.NewGuid():N}"[..8].ToUpperInvariant());
        var created = Assert.Single(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Id == id);
        Assert.Equal(OrganizationState.Active, created.State);
        Assert.True(created.IsCurrent);
        Assert.True(created.OwnRoles);
        using (var open = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        }

        // An active organization is suspended before it may be deleted.
        using (var early = await admin.DeleteAsync($"/api/v1/organizations/{id}?confirmation={code}"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        using (var verification = await admin.GetAsync($"/api/v1/verification/{code}-0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ"))
        {
            // A visitor learns nothing of a suspended organization, not even that there is one.
            Assert.Equal(HttpStatusCode.NotFound, verification.StatusCode);
            Assert.Equal("verification_not_found", await ApiClient.ProblemCodeAsync(verification));
        }

        using (var suspended = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal(HttpStatusCode.NotFound, suspended.StatusCode);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        using (var resumed = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/rotate-passwords", null));
        using (var rotated = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));

        // The outbox of a suspended organization is read once it is resumed: the operator is told so, not a failed
        // connection of the application's role it locked.
        using (var said = new StringWriter())
        using (var refused = new StringWriter())
        {
            Assert.Equal(1, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["outbox", "dead", code], said, refused, TestContext.Current.CancellationToken));
            Assert.StartsWith($"The organization {code} is suspended", refused.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        // A command that fails on its way (here a restore from a folder that does not exist) ends with exit code 1 and
        // one line, not with an unhandled exception; the organization stays as it was.
        using (var said = new StringWriter())
        using (var failed = new StringWriter())
        {
            var missing = Path.Combine(Path.GetTempPath(), $"odc-no-backup-{Guid.NewGuid():N}");
            Assert.Equal(1, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["restore", code, missing], said, failed, TestContext.Current.CancellationToken));
            Assert.StartsWith("FAILED: ", failed.ToString(), StringComparison.Ordinal);
            Assert.Empty(said.ToString());
        }

        using (var unconfirmed = await admin.DeleteAsync($"/api/v1/organizations/{id}?confirmation=WRONG"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        }

        // Audit DB-01: the deletion is decided for a later day and can be taken back; nothing of the organization goes
        // until then. The master's application role could not have decided it: only the owner writes the decision.
        await ExpectNoContentAsync(await admin.DeleteAsync($"/api/v1/organizations/{id}?confirmation={code}"));
        var decided = Assert.Single(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Id == id);
        Assert.Equal(OrganizationState.Deleting, decided.State);
        Assert.True(decided.DeleteAfter > DateTimeOffset.UtcNow.AddDays(1));
        await using (var requests = new NpgsqlConnection(app.Services.GetRequiredService<MasterDatabase>().ApplicationConnectionString))
        {
            await requests.OpenAsync(TestContext.Current.CancellationToken);
            await using var hurry = new NpgsqlCommand("UPDATE organizations SET delete_after = now()", requests);
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => hurry.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/cancel-deletion", null));
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        using (var kept = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));

        await ExpectNoContentAsync(await admin.DeleteAsync($"/api/v1/organizations/{id}?confirmation={code}&atOnce=true"));
        Assert.DoesNotContain(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Id == id);

        // Review I8.4: its audit trail was kept by the platform before the database went, and the operator reads it.
        var exported = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .SingleAsync(e => e.Action == AuditActions.OrganizationTrailExported && e.EntityId == id.ToString(), TestContext.Current.CancellationToken));
        var details = exported.Details ?? string.Empty;
        var file = details[(details.LastIndexOf(' ') + 1)..];
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["audit-archive", "show", AuditArchives.PlatformTrail, file], output, error, TestContext.Current.CancellationToken));
        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(lines, static l => l.Contains("\"action\":\"structure.changed\"", StringComparison.Ordinal));
        Assert.All(lines, static l => JsonDocument.Parse(l).Dispose());
        Assert.Equal(1, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["audit-archive", "show", AuditArchives.PlatformTrail, "missing.jsonl.odc"], output, error, TestContext.Current.CancellationToken));
        var archive = app.Services.GetRequiredService<AuditArchives>();
        Assert.DoesNotContain("structure.changed", Encoding.UTF8.GetString(await File.ReadAllBytesAsync(Path.Combine(archive.Folder, file), TestContext.Current.CancellationToken)), StringComparison.Ordinal);
        await using var connection = new NpgsqlConnection(app.AdministrationConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_database WHERE datname = @a", created.DatabaseName));
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_roles WHERE starts_with(rolname, @a)", created.DatabaseName + "_"));
    }

    [Fact]
    public async Task A_deletion_cut_off_is_finished_by_the_background_work_and_the_organizations_archives_stay_readable()
    {
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));

        // An archive the operator made earlier, encrypted with the organization's own key (review R5-Q01).
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;
        var archives = app.Services.GetRequiredService<AuditArchives>();
        Directory.CreateDirectory(archives.Folder);
        var name = $"{code.ToLowerInvariant()}-before-20260101-20261208-020000.jsonl.odc";
        var path = Path.Combine(archives.Folder, name);
        await using (var target = File.Create(path))
        {
            using var writer = EncryptedFile.Write(target, app.Services.GetRequiredService<FileKeys>().Of(organization), AuditArchives.Binding);
            await writer.WriteAsync("{\"action\":\"structure.changed\"}\n"u8.ToArray(), TestContext.Current.CancellationToken);
            await writer.CompleteAsync(TestContext.Current.CancellationToken);
        }

        // And one of its archives damaged on the disk (reviews R4-V05, R5-V05): it no longer stops the deletion.
        var damaged = Path.Combine(archives.Folder, $"{code.ToLowerInvariant()}-before-20260101-20261208-030000-{id:N}.jsonl.odc");
        await File.WriteAllBytesAsync(damaged, [1, 2, 3], TestContext.Current.CancellationToken);

        // A deletion whose request was cut off after it began (review R5-Q03): the background work finishes it.
        await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var stored = await master.Organizations.SingleAsync(o => o.Id == id, TestContext.Current.CancellationToken);
            var now = DateTimeOffset.UtcNow;
            stored.BeginDeletion(services.GetRequiredService<OrganizationSecrets>().SealDeletion(stored, now, now), now);
            await services.GetRequiredService<MasterDatabase>().SaveAsOwnerAsync(master, TestContext.Current.CancellationToken);
            return true;
        });
        registry.Invalidate();
        await app.Services.GetRequiredService<OrganizationCreationService>().FinishDeletionsAsync(TestContext.Current.CancellationToken);
        await Eventually.UntilAsync(
            async () => !await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Organizations.AnyAsync(o => o.Id == id, TestContext.Current.CancellationToken)),
            TimeSpan.FromSeconds(60),
            "the background work finishing the deletion");

        // The earlier archive is the platform's now: read with its former code or as the platform's, under the same name.
        foreach (var trail in new[] { code, AuditArchives.PlatformTrail })
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(0, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["audit-archive", "show", trail, name], output, error, TestContext.Current.CancellationToken));
            Assert.Contains("\"action\":\"structure.changed\"", output.ToString(), StringComparison.Ordinal);
        }

        var exported = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .SingleAsync(e => e.Action == AuditActions.OrganizationTrailExported && e.EntityId == id.ToString(), TestContext.Current.CancellationToken));
        Assert.Contains("перешифрованих ключем платформи: 1", exported.Details, StringComparison.Ordinal);

        // The damaged archive is kept unchanged beside them, and the platform's trail says so.
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(damaged + ".damaged", TestContext.Current.CancellationToken));
        Assert.False(File.Exists(damaged));
        var setAside = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .SingleAsync(e => e.Action == AuditActions.OrganizationArchiveDamaged && e.EntityId == id.ToString(), TestContext.Current.CancellationToken));
        Assert.Contains(Path.GetFileName(damaged) + ".damaged", setAside.Details, StringComparison.Ordinal);
        File.Delete(path);
        File.Delete(damaged + ".damaged");
    }

    [Fact]
    public async Task An_organization_is_created_in_the_background_with_the_administrators_choice_of_its_root()
    {
        // Review I7.7: the request only registers it; review I8.1: the root unit gets the type and order chosen, not the
        // first organization type.
        using var admin = await app.Accounts.AdminAsync();
        var typeCode = $"F{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var typeId = (await admin.PostAsync<CreatedIdDto>("/api/v1/unit-types", new { code = typeCode, name = $"Фонд {typeCode}", description = (string?)null, icon = (string?)null, isOrganization = true, sortOrder = 500 })).Id;
        var code = $"B{Guid.NewGuid():N}"[..8].ToUpperInvariant();

        var id = await RequestOrganizationAsync(admin, code, typeId, 42);
        var registered = Assert.Single(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Id == id);
        Assert.True(registered.State == OrganizationState.Active || (registered.State == OrganizationState.Creating && registered.CreationStep is not null), $"{registered.State} {registered.CreationStep}");
        await WaitUntilActiveAsync(admin, code);

        var root = await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units/{id}");
        Assert.Equal((typeId, 42), (root.GetProperty("type").GetProperty("id").GetGuid(), root.GetProperty("sortOrder").GetInt32()));

        // A creation a stopped server left (registered, nothing created yet) is finished by the next round with the
        // stored choice as well.
        var left = $"L{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var leftId = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var organization = new Organization(Guid.CreateVersion7(), left, $"Перервана {left}", services.GetRequiredService<OrganizationDatabases>().NameFor(left));
            var secrets = services.GetRequiredService<OrganizationSecrets>();
            organization.BeginCreation(
                secrets.ProtectPassword(organization.Id, $"owner-{Guid.NewGuid():N}"),
                secrets.ProtectPassword(organization.Id, $"app-{Guid.NewGuid():N}"),
                services.GetRequiredService<FileKeys>().NewFor(organization.Id),
                typeId,
                7);
            master.Organizations.Add(organization);
            await master.SaveChangesAsync(TestContext.Current.CancellationToken);
            return organization.Id;
        });
        await app.Services.GetRequiredService<OrganizationCreationService>().RunOnceAsync(TestContext.Current.CancellationToken);
        await WaitUntilActiveAsync(admin, left);
        var leftRoot = await admin.GetAsync<JsonElement>($"/o/{left}/api/v1/organization-units/{leftId}");
        Assert.Equal((typeId, 7), (leftRoot.GetProperty("type").GetProperty("id").GetGuid(), leftRoot.GetProperty("sortOrder").GetInt32()));
    }

    [Fact]
    public async Task A_creation_that_fails_in_the_background_leaves_nothing_and_is_audited()
    {
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var code = $"E{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var databases = app.Services.GetRequiredService<OrganizationDatabases>();

        // Passwords the server cannot read: the roles cannot be created.
        var id = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var adminId = await master.Users.Where(static u => u.Email == OdcApplication.AdminEmail).Select(static u => u.Id).SingleAsync(TestContext.Current.CancellationToken);
            var type = await master.UnitTypes.Where(static t => t.IsOrganization).Select(static t => t.Id).FirstAsync(TestContext.Current.CancellationToken);
            var organization = new Organization(Guid.CreateVersion7(), code, $"Невдала {code}", databases.NameFor(code));
            organization.BeginCreation("not-a-protected-password", "not-a-protected-password", services.GetRequiredService<FileKeys>().NewFor(organization.Id), type, 1, adminId);
            master.Organizations.Add(organization);
            await master.SaveChangesAsync(TestContext.Current.CancellationToken);
            return organization.Id;
        });
        await app.Services.GetRequiredService<OrganizationCreationService>().RunOnceAsync(TestContext.Current.CancellationToken);

        await Eventually.UntilAsync(
            async () => !(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations")).Exists(o => o.Id == id),
            TimeSpan.FromSeconds(60),
            "The failed creation was removed");
        using (var gone = await admin.GetAsync($"/api/v1/organizations/{code}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        }

        var failure = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .Where(static e => e.Action == AuditActions.OrganizationCreationFailed)
            .Where(e => e.Details!.Contains(code))
            .SingleAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OdcApplication.AdminEmail, failure.UserName, ignoreCase: true);
        await using var connection = new NpgsqlConnection(app.AdministrationConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_database WHERE datname = @a", databases.NameFor(code)));
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_roles WHERE starts_with(rolname, @a)", databases.NameFor(code) + "_"));
    }

    [Fact]
    public async Task A_platform_administrator_sees_an_organization_in_detail_and_nobody_else_does()
    {
        using var admin = await app.Accounts.AdminAsync();

        // A new employee, who has not activated the account yet.
        var email = $"detail-{Guid.NewGuid():N}@odc.local";
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        var org = Assert.Single(await admin.GetAsync<List<OrganizationListItemDto>>("/api/v1/organizations"), o => o.Code == "ORG");

        // An active organization: its own database gives the counts, the positions, the administrators and the events.
        var details = await admin.GetAsync<OrganizationDetailsDto>("/api/v1/organizations/org");
        Assert.Equal("ORG", details.Code);
        Assert.NotNull(details.Content);
        Assert.True(details.Content.Units > 0);
        Assert.True(details.Storage.DatabaseSize > 0);
        Assert.True(details.Storage.IsCurrent);
        Assert.Equal(org.MemberCount, details.MemberCount);
        var hr = Assert.Single(details.People, p => p.Email == Demo.Hr);
        Assert.NotNull(hr.Position);
        Assert.NotNull(hr.Unit);
        Assert.Contains(details.Administrators, p => p.Email == Demo.Hr);
        Assert.DoesNotContain(details.Administrators, p => p.Email == Demo.Engineer);
        Assert.DoesNotContain(details.People, p => p.Email == Demo.FundHead);
        Assert.Contains(details.People, p => p.Email == email && p.AwaitsActivation);

        // A suspended one: its database is closed, so the people come from their accounts and the events from the platform's trail.
        var (id, code) = await CreateOrganizationAsync(admin);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        var suspended = await admin.GetAsync<OrganizationDetailsDto>($"/api/v1/organizations/{code}");
        Assert.Equal(OrganizationState.Suspended, suspended.State);
        Assert.Null(suspended.Content);
        Assert.Empty(suspended.Administrators);
        Assert.Contains(suspended.RecentEvents, e => e.Action == AuditActions.OrganizationSuspended);

        // The audit log of one trail: the organization's own entries and the platform's about it ("Увесь журнал").
        var log = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?trail={code}&pageSize=100");
        Assert.Contains(log.Items, e => e.Action == AuditActions.OrganizationSuspended && e.EntityId == id.ToString());
        Assert.All(log.Items, e => Assert.True(e.EntityId == id.ToString() || e.OrganizationCode == code || e.Details?.StartsWith($"[{code}]", StringComparison.Ordinal) == true));
        var orgLog = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=ORG&pageSize=100");
        Assert.DoesNotContain(orgLog.Items, e => e.OrganizationCode is not null && e.OrganizationCode != "ORG");
        Assert.DoesNotContain(orgLog.Items, e => e.EntityId == id.ToString());
        var platformLog = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=platform&pageSize=100");
        Assert.All(platformLog.Items, e => Assert.Null(e.OrganizationCode));

        using (var unknown = await admin.GetAsync("/api/v1/organizations/NOPE"))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }

        // An administrator of one organization is not a platform administrator.
        using var hrClient = await app.Accounts.SignInAsync(Demo.Hr);
        using var refused = await hrClient.GetAsync("/api/v1/organizations/ORG");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task The_files_of_an_organization_are_encrypted_in_its_own_folder()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        const string text = "Таємний зміст документа для перевірки шифрування";
        var id = await DocumentRegistry.SubmitAsync(engineer, "Перевірка шифрування", text, director.Context!.User!.Id);
        var org = (await app.Services.GetRequiredService<OrganizationRegistry>().FindByCodeAsync("ORG", TestContext.Current.CancellationToken))!;

        var files = Directory.EnumerateFiles(Path.Combine(app.StorageRoot, "orgs", org.Id.ToString("N")), "*", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);
        var plain = Encoding.UTF8.GetBytes(text);
        foreach (var file in files)
        {
            var bytes = await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken);
            Assert.Equal("ODC3"u8.ToArray(), bytes[..4]);
            Assert.Equal(-1, bytes.AsSpan().IndexOf(plain));
        }

        Assert.All(Directory.EnumerateDirectories(app.StorageRoot), static d => Assert.True(Path.GetFileName(d) is "orgs" or "platform", d));
        using var download = await engineer.GetAsync($"/api/v1/documents/{id}/file");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(text, await download.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_interrupted_rotation_of_the_passwords_is_settled_by_the_passwords_the_roles_accept()
    {
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var owner = $"Owner-{Guid.NewGuid():N}";
        var application = $"App-{Guid.NewGuid():N}";

        var (abandoned, keptCurrent, completed, madeCurrent, nothingLeft) = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var secrets = services.GetRequiredService<OrganizationSecrets>();
            var provisioning = services.GetRequiredService<OrganizationProvisioning>();
            var organization = await master.Organizations.SingleAsync(o => o.Id == id, TestContext.Current.CancellationToken);
            var current = organization.OwnerPassword;

            // Interrupted before the roles changed: the new passwords are forgotten.
            organization.BeginPasswordChange(secrets.ProtectPassword(id, $"Never-{Guid.NewGuid():N}"), secrets.ProtectPassword(id, $"Never-{Guid.NewGuid():N}"));
            await services.GetRequiredService<MasterDatabase>().SaveAsOwnerAsync(master, TestContext.Current.CancellationToken);
            var abandoned = await provisioning.SettlePasswordChangeAsync(organization, TestContext.Current.CancellationToken);
            var keptCurrent = organization.PendingOwnerPassword is null && organization.OwnerPassword == current;

            // Interrupted after the roles changed: the new passwords become the current ones.
            organization.BeginPasswordChange(secrets.ProtectPassword(id, owner), secrets.ProtectPassword(id, application));
            await services.GetRequiredService<MasterDatabase>().SaveAsOwnerAsync(master, TestContext.Current.CancellationToken);
            await services.GetRequiredService<OrganizationDatabaseAdmin>().ChangePasswordsAsync(organization, owner, application, TestContext.Current.CancellationToken);
            var completed = await provisioning.SettlePasswordChangeAsync(organization, TestContext.Current.CancellationToken);
            var madeCurrent = organization.PendingOwnerPassword is null && secrets.UnprotectPassword(id, organization.OwnerPassword!) == owner;
            return (abandoned, keptCurrent, completed, madeCurrent, !await provisioning.SettlePasswordChangeAsync(organization, TestContext.Current.CancellationToken));
        });

        Assert.True(abandoned && keptCurrent, "a rotation the roles never saw is forgotten");
        Assert.True(completed && madeCurrent, "a rotation the roles took is completed");
        Assert.True(nothingLeft, "nothing is left to settle");
        app.Services.GetRequiredService<OrganizationRegistry>().Invalidate();
        using var open = await admin.GetAsync($"/o/{code}/api/v1/organization-units");
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }

    [Fact]
    public async Task One_organization_is_restored_from_its_backup_and_another_stays_as_it_was()
    {
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var before = $"{code}-B";
        var after = $"{code}-A";
        var fundAfter = $"FUND-R{Random.Shared.Next(100, 999)}";
        await AddUnitAsync(admin, code, id, before);
        Assert.Contains(before, (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);

        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        registry.Invalidate();
        var organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;

        // The chain of a new organization's trail begins with its creation, so what was written there since is linked
        // without waiting for the first verification (review R5-C07).
        await using (var own = new NpgsqlConnection(app.Services.GetRequiredService<OrganizationDatabases>().ConnectionStringOf(organization)))
        {
            await own.OpenAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1L, await ScalarAsync<long>(own, "SELECT count(*) FROM audit_checkpoints WHERE kind = 'Genesis'"));
            Assert.True(await ScalarAsync<long>(own, "SELECT count(*) FROM audit_links") > 0);
            Assert.Equal(0L, await ScalarAsync<long>(own, "SELECT count(*) FROM audit_entries e WHERE NOT EXISTS (SELECT 1 FROM audit_links l WHERE l.entry_id = e.id)"));
        }

        Assert.True((await app.Services.GetRequiredService<AuditTrails>().VerifyAsync(organization, full: true, byOperator: false, TestContext.Current.CancellationToken)).IsWhole);
        var backups = app.Services.GetRequiredService<OrganizationBackups>();
        var folder = await backups.BackupAsync(organization, scheduled: false, null, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(folder, OrganizationBackups.DumpFile)));
        Assert.Equal("ODC3"u8.ToArray(), (await File.ReadAllBytesAsync(Path.Combine(folder, OrganizationBackups.DumpFile), TestContext.Current.CancellationToken))[..4]);

        await AddUnitAsync(admin, code, id, after);
        var fundRoot = (await registry.FindByCodeAsync("FUND", TestContext.Current.CancellationToken))!.Id;
        await AddUnitAsync(admin, "FUND", fundRoot, fundAfter);

        // A whole backup only: written under a temporary name, renamed at the end, the key in the manifest.
        Assert.False(Directory.Exists(folder + OrganizationBackups.TemporarySuffix));
        var written = JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllTextAsync(Path.Combine(folder, OrganizationBackups.ManifestFile), TestContext.Current.CancellationToken), JsonSerializerOptions.Web)!;
        Assert.Equal(organization.FileKey, written.FileKey);

        // Only a suspended organization is restored.
        await Assert.ThrowsAsync<DomainException>(() => backups.RestoreAsync(organization, folder, withoutTrail: false, null, TestContext.Current.CancellationToken));
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        registry.Invalidate();
        organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;

        // A damaged backup changes nothing.
        var damaged = folder + "-damaged";
        CopyFolder(folder, damaged);
        await using (var dump = new FileStream(Path.Combine(damaged, OrganizationBackups.DumpFile), FileMode.Open))
        {
            dump.SetLength(dump.Length - 10);
        }

        await Assert.ThrowsAnyAsync<Exception>(() => backups.RestoreAsync(organization, damaged, withoutTrail: false, null, TestContext.Current.CancellationToken));

        // One of a schema this version does not know (a newer version, or before a squash) too, with the cause (R5-B01).
        var unknown = folder + "-unknown";
        CopyFolder(folder, unknown);
        foreach (var file in Directory.EnumerateFiles(unknown, "manifest.*").ToList())
        {
            File.Delete(file);
        }

        await OrganizationBackups.WriteManifestAsync(unknown, written with { SchemaVersion = "20200101000000_Squashed" }, app.Services.GetRequiredService<FileKeys>().Of(organization), TestContext.Current.CancellationToken);
        var squashed = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreAsync(organization, unknown, withoutTrail: false, null, TestContext.Current.CancellationToken));
        Assert.Contains("20200101000000_Squashed", squashed.Message, StringComparison.Ordinal);

        // A backup of another organization is refused before anything changes.
        var foreign = await backups.BackupAsync((await registry.FindByCodeAsync("FUND", TestContext.Current.CancellationToken))!, scheduled: false, null, TestContext.Current.CancellationToken);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreAsync(organization, foreign, withoutTrail: false, null, TestContext.Current.CancellationToken));
        Assert.Equal($"The backup is of the organization FUND, not of {code}.", refused.Message);

        var outcome = await backups.RestoreAsync(organization, folder, withoutTrail: false, null, TestContext.Current.CancellationToken);
        Assert.Equal(id, outcome.Backup.OrganizationId);
        Assert.Null(outcome.TrailProblems);
        Assert.False(outcome.EarlierKey);
        Assert.Empty(outcome.UnreadableFiles);
        await using (var connection = new NpgsqlConnection(app.AdministrationConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM pg_database WHERE datname IN (@a, @b)", organization.DatabaseName + OrganizationDatabaseAdmin.RestoreSuffix, organization.DatabaseName + OrganizationDatabaseAdmin.PreviousSuffix));
        }

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        var restored = (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText();
        Assert.Contains(before, restored, StringComparison.Ordinal);
        Assert.DoesNotContain(after, restored, StringComparison.Ordinal);
        Assert.Contains(fundAfter, (await admin.GetAsync<JsonElement>("/o/FUND/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);
        await AssertTrailKeptAsync(id, code, after, outcome);
    }

    [Fact]
    public async Task An_organization_whose_database_is_gone_resumes_only_after_a_restore()
    {
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var kept = $"{code}-K";
        await AddUnitAsync(admin, code, id, kept);

        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        registry.Invalidate();
        var backups = app.Services.GetRequiredService<OrganizationBackups>();
        var folder = await backups.BackupAsync((await registry.FindAsync(id, TestContext.Current.CancellationToken))!, scheduled: false, null, TestContext.Current.CancellationToken);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        registry.Invalidate();
        var organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;

        // The database is lost (a disk, an operator's mistake).
        NpgsqlConnection.ClearAllPools();
        await using (var connection = new NpgsqlConnection(app.AdministrationConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await TestDatabases.DropAsync(connection, organization.DatabaseName, TestContext.Current.CancellationToken);
        }

        // Resuming it now would serve nothing: it is refused and the organization stays suspended.
        using (var refused = await admin.PostAsync($"/api/v1/organizations/{id}/resume", null))
        {
            Assert.Equal("organization_database_missing", await ApiClient.ProblemCodeAsync(refused));
        }

        // The audit trail went with it: only the operator's explicit word lets the restore go on (audit DB-04).
        var asked = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreAsync(organization, folder, withoutTrail: false, null, TestContext.Current.CancellationToken));
        Assert.Contains("--without-trail", asked.Message, StringComparison.Ordinal);

        // The backup is restored where there is no database to put aside, and the resumed organization serves at once.
        var outcome = await backups.RestoreAsync(organization, folder, withoutTrail: true, null, TestContext.Current.CancellationToken);
        Assert.Null(outcome.Replaced.Archive);
        Assert.NotNull(outcome.Replaced.Lost);
        Assert.NotNull(outcome.TrailProblems);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        Assert.Contains(kept, (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);
        var entityId = id.ToString();
        var details = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .Where(e => e.Action == AuditActions.OrganizationRestored && e.EntityId == entityId)
            .Select(static e => e.Details)
            .SingleAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Попереднього журналу аудиту не збережено", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_that_meets_a_held_lifecycle_lock_puts_the_organization_off_and_serves_it_once_the_lock_is_free()
    {
        // Review R4-Y04 = R5-Y03: a backup or a restore under way held a start for as long as it ran; now the start waits
        // Organizations:StartLockWaitSeconds (two seconds here), leaves the organization unavailable and goes on, and the
        // background work prepares it once the lock is free.
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var schema = app.Services.GetRequiredService<OrganizationSchema>();
        var connectionString = app.Services.GetRequiredService<MasterDatabase>().ApplicationConnectionString;

        await using (var held = await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(id), wait: true, TestContext.Current.CancellationToken))
        {
            Assert.NotNull(held);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(TestContext.Current.CancellationToken);
            }

            Assert.Contains(id, schema.GetDeferredOrganizations());
            using var unavailable = await admin.GetAsync($"/o/{code}/api/v1/organization-units");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
            Assert.Equal("organization_unavailable", await ApiClient.ProblemCodeAsync(unavailable));

            // Still held: the background work's round leaves it waiting.
            await app.Services.GetRequiredService<DeferredOrganizationsService>().PrepareDeferredAsync(TestContext.Current.CancellationToken);
            Assert.Contains(id, schema.GetDeferredOrganizations());
        }

        await app.Services.GetRequiredService<DeferredOrganizationsService>().PrepareDeferredAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(id, schema.GetDeferredOrganizations());
        Assert.Contains(code, (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_organization_repaired_elsewhere_loses_the_failed_mark_of_this_process()
    {
        // The mark lives in the memory of each process: a repair made by another one left this one answering 503 until its
        // restart.
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var schema = app.Services.GetRequiredService<OrganizationSchema>();
        var service = app.Services.GetRequiredService<DeferredOrganizationsService>();
        var connectionString = app.Services.GetRequiredService<MasterDatabase>().ApplicationConnectionString;

        schema.Failed(id);
        using (var unavailable = await admin.GetAsync($"/o/{code}/api/v1/organization-units"))
        {
            Assert.Equal("organization_unavailable", await ApiClient.ProblemCodeAsync(unavailable));
        }

        // Another operation is at work on it: it waits for the lock like an organization a start put off.
        await using (var held = await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(id), wait: true, TestContext.Current.CancellationToken))
        {
            Assert.NotNull(held);
            service.EndPauses();
            await service.RecheckFailedAsync(TestContext.Current.CancellationToken);
            Assert.Contains(id, schema.GetDeferredOrganizations());
        }

        // The database works: the check alone takes the mark off.
        schema.Failed(id);
        service.EndPauses();
        await service.RecheckFailedAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(id, schema.GetFailedOrganizations());
        Assert.Contains(code, (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_organization_whose_role_was_broken_is_prepared_as_a_start_would_and_a_suspended_one_is_left_alone()
    {
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var schema = app.Services.GetRequiredService<OrganizationSchema>();
        var service = app.Services.GetRequiredService<DeferredOrganizationsService>();
        var organization = (await registry.FindAsync(id, TestContext.Current.CancellationToken))!;

        // The application role may no longer sign in: the check fails, the preparation repairs the role.
        await using (var connection = new NpgsqlConnection(app.AdministrationConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var sql = $"ALTER ROLE \"{OrganizationDatabases.AppRole(organization.DatabaseName)}\" NOLOGIN";
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        schema.Failed(id);
        service.EndPauses();
        await service.RecheckFailedAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(id, schema.GetFailedOrganizations());
        Assert.Contains(code, (await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units")).GetRawText(), StringComparison.Ordinal);

        // A suspended one serves nobody: its mark stays until it is resumed, and its role stays locked.
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        schema.Failed(id);
        service.EndPauses();
        await service.RecheckFailedAsync(TestContext.Current.CancellationToken);
        Assert.Contains(id, schema.GetFailedOrganizations());
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        Assert.DoesNotContain(id, schema.GetFailedOrganizations());
    }

    [Fact]
    public async Task A_restore_cut_off_between_its_database_and_its_files_is_finished_before_the_organization_resumes()
    {
        // Review R5-N08: a signal or a crash between the swap of the database and that of the files left an organization
        // serving a restored database with its old files. The marker written before the swap makes the resumption (and the
        // start, and the next restore) finish the move first.
        app.RequireServer();
        using var admin = await app.Accounts.AdminAsync();
        var (id, _) = await CreateOrganizationAsync(admin);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));

        // What a restore cut off right after the database's swap leaves: the marker and the restored files staged beside the
        // organization's own.
        var root = StorageOptions.RootOf(app.Services.GetRequiredService<IOptions<StorageOptions>>().Value, app.Services.GetRequiredService<IHostEnvironment>());
        var files = StorageOptions.OrganizationFolder(root, id);
        Directory.CreateDirectory(files);
        await File.WriteAllTextAsync(Path.Combine(files, "old.txt"), "old", TestContext.Current.CancellationToken);
        var staged = Directory.CreateDirectory(files + ".restore").FullName;
        await File.WriteAllTextAsync(Path.Combine(staged, "restored.txt"), "restored", TestContext.Current.CancellationToken);
        var marker = OrganizationBackups.RestoringMarkerOf(root, id);
        await File.WriteAllTextAsync(marker, "{}", TestContext.Current.CancellationToken);

        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));

        Assert.False(File.Exists(marker));
        Assert.False(Directory.Exists(staged));
        Assert.False(Directory.Exists(files + ".previous"));
        Assert.True(File.Exists(Path.Combine(files, "restored.txt")));
        Assert.False(File.Exists(Path.Combine(files, "old.txt")));
    }

    [Fact]
    public async Task A_backup_finishes_a_restore_cut_off_before_it_copies_anything()
    {
        // Review R5-Z01: a copy made then held the restored database with the files of before, and looked whole.
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        var root = StorageOptions.RootOf(app.Services.GetRequiredService<IOptions<StorageOptions>>().Value, app.Services.GetRequiredService<IHostEnvironment>());
        var files = StorageOptions.OrganizationFolder(root, id);
        Directory.CreateDirectory(files);
        await File.WriteAllTextAsync(Path.Combine(files, "old.txt"), "old", TestContext.Current.CancellationToken);
        var staged = Directory.CreateDirectory(files + ".restore").FullName;
        await File.WriteAllTextAsync(Path.Combine(staged, "restored.txt"), "restored", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(OrganizationBackups.RestoringMarkerOf(root, id), "{}", TestContext.Current.CancellationToken);

        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["backup", code], output, error, TestContext.Current.CancellationToken));

        Assert.False(File.Exists(OrganizationBackups.RestoringMarkerOf(root, id)));
        Assert.False(Directory.Exists(staged));
        var backups = Path.GetDirectoryName(app.Services.GetRequiredService<AuditArchives>().Folder)!;
        var folder = Assert.Single(Directory.GetDirectories(backups, $"{code.ToLowerInvariant()}-*"));
        using var copied = System.IO.Compression.ZipFile.OpenRead(Path.Combine(folder, OrganizationBackups.FilesFile));
        Assert.Contains(copied.Entries, static e => e.FullName == "restored.txt");
        Assert.DoesNotContain(copied.Entries, static e => e.FullName == "old.txt");
    }

    [Fact]
    public async Task An_operators_repair_of_the_masters_role_waits_for_a_start_under_way()
    {
        // Reviews R4-X03, R5-Z02 and R5-Z03: one lock of the master for every start and every command, held by a session that
        // confirms it before each step that cannot be undone.
        app.RequireServer();
        await using var scope = app.Services.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        var master = app.Services.GetRequiredService<MasterDatabase>();
        Task repair;
        await using (var start = await initializer.HoldStartLockAsync(TestContext.Current.CancellationToken))
        {
            await start.EnsureHeldAsync(TestContext.Current.CancellationToken);
            Assert.Null(await MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.Start, wait: false, TestContext.Current.CancellationToken));
            repair = initializer.RepairMasterRoleAsync(TestContext.Current.CancellationToken);
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            Assert.False(repair.IsCompleted);
        }

        await repair.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_restored_organization_forgets_whoever_was_erased_since_its_backup()
    {
        // Reviews R5-C03 and R5-D08: the restore of an organization calls the repeated erasure, and nothing else held it to.
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        var token = TestContext.Current.CancellationToken;
        using var admin = await app.Accounts.AdminAsync();
        var (id, code) = await CreateOrganizationAsync(admin);
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        registry.Invalidate();
        var organization = (await registry.FindAsync(id, token))!;
        var email = $"gone-{code.ToLowerInvariant()}@odc.test";
        var profile = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var user = new User(email, "Петренко", "Олена", null) { NormalizedEmail = email.ToUpperInvariant(), NormalizedUserName = email.ToUpperInvariant() };
            user.SetActive(false);
            master.Users.Add(user);
            await master.SaveChangesAsync(token);
            return MemberProfile.Of(user);
        });
        var scopes = app.Services.GetRequiredService<OrganizationScopes>();
        await scopes.RunAsync(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            db.Members.Add(new Member(profile));
            await db.SaveChangesAsync(token);
        });
        var backups = app.Services.GetRequiredService<OrganizationBackups>();
        var folder = await backups.BackupAsync(organization, scheduled: false, null, token);
        Assert.Null((await app.Services.GetRequiredService<AccountAnonymization>().AnonymizeAsync(email, confirmed: true, token)).Refusal);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/suspend", null));
        registry.Invalidate();
        organization = (await registry.FindAsync(id, token))!;

        var outcome = await backups.RestoreAsync(organization, folder, withoutTrail: false, null, token);

        Assert.Equal(1, outcome.ErasedAgain);
        await ExpectNoContentAsync(await admin.PostAsync($"/api/v1/organizations/{id}/resume", null));
        registry.Invalidate();
        organization = (await registry.FindAsync(id, token))!;
        var restored = await scopes.RunAsync(organization, services => services.GetRequiredService<OrganizationDbContext>().Members.AsNoTracking().Where(m => m.Id == profile.Id).Select(static m => m.Email).SingleAsync(token));
        Assert.EndsWith(User.AnonymizedDomain, restored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_erased_account_is_not_put_to_use_again()
    {
        // Review R5-D03: the next restore of the platform from a backup of before the erasure would erase it without asking.
        app.RequireServer();
        var token = TestContext.Current.CancellationToken;
        using var admin = await app.Accounts.AdminAsync();
        var email = $"erased-{Guid.NewGuid():N}@odc.test";
        var person = await app.InScopeAsync(async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            var user = new User(email, "Петренко", "Олена", null) { NormalizedEmail = email.ToUpperInvariant(), NormalizedUserName = email.ToUpperInvariant() };
            user.SetActive(false);
            master.Users.Add(user);
            await master.SaveChangesAsync(token);
            return user.Id;
        });
        Assert.Null((await app.Services.GetRequiredService<AccountAnonymization>().AnonymizeAsync(email, confirmed: true, token)).Refusal);

        using var unblocked = await admin.PutAsync($"/api/v1/users/{person}/status", new { isActive = true });
        Assert.False(unblocked.IsSuccessStatusCode, "An erased account was unblocked.");
        Assert.Equal("account_erased", await ApiClient.ProblemCodeAsync(unblocked));
        using var reset = await admin.DeleteAsync($"/api/v1/users/{person}/lockout");
        Assert.Equal("account_erased", await ApiClient.ProblemCodeAsync(reset));

        // The operator's command gives it no power either, and the account stays as the erasure left it.
        var grant = await app.Services.GetRequiredService<AdministratorGrants>().GrantAsync($"{person:N}{User.AnonymizedDomain}", confirmed: true, token);
        Assert.NotNull(grant.Refusal);
        var after = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == person, token));
        Assert.True(after.IsAnonymized);
        Assert.False(after.IsActive);
        Assert.Throws<DomainException>(() => after.SetActive(true));
    }

    /// <summary>
    /// Creates a top-level organization through the structure form (a database of its own).
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <returns>The organization's identifier and code.</returns>
    private static async Task<(Guid Id, string Code)> CreateOrganizationAsync(ApiClient admin)
    {
        var types = await admin.GetAsync<JsonElement>("/api/v1/unit-types");
        var type = (types.ValueKind == JsonValueKind.Array ? types : types.GetProperty("items")).EnumerateArray().First(static t => t.GetProperty("isOrganization").GetBoolean());
        var code = $"T{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var id = await RequestOrganizationAsync(admin, code, type.GetProperty("id").GetGuid(), 90);
        await WaitUntilActiveAsync(admin, code);
        return (id, code);
    }

    /// <summary>
    /// Asks for a new organization: the request registers it and answers 202 with the organization's address; the
    /// creation runs in the background.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="code">The code.</param>
    /// <param name="typeId">The unit type of the root.</param>
    /// <param name="sortOrder">The display order of the root.</param>
    /// <returns>The organization's identifier.</returns>
    private static async Task<Guid> RequestOrganizationAsync(ApiClient admin, string code, Guid typeId, int sortOrder)
    {
        using var created = await admin.PostAsync(
            "/api/v1/organization-units",
            new { code, name = $"Тестова організація {code}", shortName = (string?)null, typeId, parentId = (Guid?)null, sortOrder, isActive = true });
        await ApiClient.ExpectAsync(created, HttpStatusCode.Accepted);
        Assert.Equal($"/api/v1/organizations/{code}", created.Headers.Location?.OriginalString);
        return (await created.Content.ReadFromJsonAsync<CreatedIdDto>(TestContext.Current.CancellationToken))!.Id;
    }

    /// <summary>
    /// Waits until the background work has created an organization.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="code">The code.</param>
    /// <returns>A task.</returns>
    private static Task WaitUntilActiveAsync(ApiClient admin, string code)
        => Eventually.UntilAsync(
            async () => (await admin.GetAsync<OrganizationDetailsDto>($"/api/v1/organizations/{code}")) is { State: OrganizationState.Active, CreationStep: null },
            TimeSpan.FromSeconds(120),
            $"The organization {code} was created in the background");

    /// <summary>
    /// Adds a division to an organization.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="organization">The organization's code.</param>
    /// <param name="parentId">Its root unit.</param>
    /// <param name="code">The division's code.</param>
    /// <returns>A task.</returns>
    private static async Task AddUnitAsync(ApiClient admin, string organization, Guid parentId, string code)
    {
        var types = await admin.GetAsync<JsonElement>("/api/v1/unit-types");
        var division = (types.ValueKind == JsonValueKind.Array ? types : types.GetProperty("items")).EnumerateArray().First(static t => !t.GetProperty("isOrganization").GetBoolean());
        using var created = await admin.PostAsync(
            $"/o/{organization}/api/v1/organization-units",
            new { code, name = $"Відділ {code}", shortName = (string?)null, typeId = division.GetProperty("id").GetGuid(), parentId, sortOrder = 5, isActive = true });
        await ApiClient.ExpectAsync(created, HttpStatusCode.Created);
    }

    /// <summary>
    /// Copies a folder (one level of files).
    /// </summary>
    /// <param name="source">The folder.</param>
    /// <param name="target">The copy.</param>
    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
    }

    /// <summary>
    /// Checks for 204 and disposes the response.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectNoContentAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await ApiClient.ExpectAsync(response, HttpStatusCode.NoContent);
        }
    }

    /// <summary>
    /// Reads one value with positional parameters <c>@a</c>, <c>@b</c>.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The query.</param>
    /// <param name="values">The parameters.</param>
    /// <returns>The value.</returns>
    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, params string[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue(((char)('a' + i)).ToString(), values[i]);
        }

        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// Checks what a restore left of the audit trail it replaced (audit DB-04): the newer events in an archive of the
    /// platform's, the restore in both trails, and a chain that verifies.
    /// </summary>
    /// <param name="id">The organization (resumed after the restore).</param>
    /// <param name="code">Its code.</param>
    /// <param name="after">The code of the unit added after the backup.</param>
    /// <param name="outcome">What the restore said.</param>
    /// <returns>A task.</returns>
    private async Task AssertTrailKeptAsync(Guid id, string code, string after, RestoreOutcome outcome)
    {
        List<string> lines = [];
        await foreach (var line in app.Services.GetRequiredService<AuditArchives>().ReadAsync(null, outcome.Replaced.Archive!.File!, TestContext.Current.CancellationToken))
        {
            lines.Add(line);
        }

        Assert.Contains(lines, line => line.Contains(after, StringComparison.Ordinal));
        Assert.Contains(lines, static line => line.StartsWith("{\"audit_checkpoint\":", StringComparison.Ordinal));

        var name = Path.GetFileName(outcome.Replaced.Archive.File!);
        var entityId = id.ToString();
        var platform = await app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking()
            .Where(e => e.Action == AuditActions.OrganizationRestored && e.EntityId == entityId)
            .Select(static e => e.Details)
            .SingleAsync(TestContext.Current.CancellationToken));
        Assert.Contains(name, platform, StringComparison.Ordinal);
        var organization = (await app.Services.GetRequiredService<OrganizationRegistry>().FindAsync(id, TestContext.Current.CancellationToken))!;
        await using (var own = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(app.Services.GetRequiredService<OrganizationDatabases>().ConnectionStringOf(organization)) { Pooling = false }.ConnectionString))
        {
            await own.OpenAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1L, await ScalarAsync<long>(own, "SELECT count(*) FROM audit_entries WHERE action = @a AND details = @b", AuditActions.OrganizationRestored, platform!));
        }

        using var output = new StringWriter();
        using var error = new StringWriter();
        var verified = await ODC.Web.Hosting.OperatorCommands.RunAsync(app.Services, ["audit-verify", code], output, error, TestContext.Current.CancellationToken);
        Assert.True(verified == 0, error.ToString());
    }
}
