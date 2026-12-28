using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The account that creates and drops the organizations' databases and roles is no superuser (only <c>CREATEDB</c> and
/// <c>CREATEROLE</c>), on a real server (reviews H7 and R5-N07). Since PostgreSQL 16 <c>CREATEROLE</c> covers only the
/// roles an account created itself, so a second administration account needs <c>GRANT … WITH ADMIN OPTION</c> on the roles
/// the first one created, and the application's refusal names exactly that grant. The CI runs the whole suite under such
/// an account too (<c>.github/workflows/ci.yml</c>).
/// </summary>
[Collection(DatabaseAccountsCollection.Name)]
public sealed class AdministrationAccountTests
{
    /// <summary>
    /// The password of the administration accounts the tests create (they exist for the length of a test).
    /// </summary>
    private const string AccountPassword = "Administration-Test-1";

    [Fact]
    public async Task An_account_with_only_createdb_and_createrole_creates_migrates_and_drops_an_organization()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // This test opens connections of its own (another role, other databases) beside the slots of the parallel classes,
        // whose pools keep idle connections for minutes: give those back first, so the server's max_connections (100)
        // has room for this test's (53300 "too many clients" in a full run otherwise).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var (organization, admin, _) = setup.Organization(account);

        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            var migrated = await admin.MigrateAsync(organization, cancellationToken);

            Assert.Equal(OrganizationDatabaseAdmin.LatestMigration(), migrated);
            Assert.True(await setup.ScalarAsync<bool>("SELECT NOT (rolsuper OR rolcreaterole OR rolcreatedb OR rolbypassrls) FROM pg_roles WHERE rolname = @name", cancellationToken, ("name", OrganizationDatabases.AppRole(organization.DatabaseName))));
            Assert.Equal(OrganizationDatabases.OwnerRole(organization.DatabaseName), await setup.ScalarAsync<string>("SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = @name", cancellationToken, ("name", organization.DatabaseName)));
            Assert.False(await setup.ScalarAsync<bool>("SELECT rolsuper FROM pg_roles WHERE rolname = @name", cancellationToken, ("name", account)));
            Assert.True(await admin.ExistsAsync(organization, cancellationToken));
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(account);
        }

        Assert.False(await setup.ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", organization.DatabaseName)));
    }

    [Fact]
    public async Task A_second_administration_account_needs_the_grant_the_refusal_names()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // This test opens connections of its own (another role, other databases) beside the slots of the parallel classes,
        // whose pools keep idle connections for minutes: give those back first, so the server's max_connections (100)
        // has room for this test's (53300 "too many clients" in a full run otherwise).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var second = await setup.CreateAccountAsync(cancellationToken);

        // The first account (the one the tests are configured with) creates the roles and the database.
        var (organization, first, _) = setup.Organization(null);
        var (_, other, _) = setup.Organization(second, organization);
        var owner = OrganizationDatabases.OwnerRole(organization.DatabaseName);
        try
        {
            await first.CreateAsync(organization, cancellationToken);

            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => other.RepairAsync(organization, cancellationToken));
            Assert.Contains($"GRANT \"{owner}\" TO \"{second}\" WITH ADMIN OPTION", refusal.Message, StringComparison.Ordinal);

            // Review R5-X05: the message names every role the grant is needed for, the master's too, and the upgrade guide.
            Assert.Contains("<database>_app", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("<master>_app", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("docs/DEPLOYMENT.md", refusal.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("holds no CREATEROLE", refusal.Message, StringComparison.Ordinal);

            // What the operator does, as the message says: the account that created the roles grants them with the admin option.
            foreach (var role in new[] { owner, OrganizationDatabases.AppRole(organization.DatabaseName) })
            {
                await setup.ExecuteAsync($"GRANT \"{role}\" TO \"{second}\" WITH ADMIN OPTION", cancellationToken);
            }

            await other.RepairAsync(organization, cancellationToken);
            await other.MigrateAsync(organization, cancellationToken);
        }
        finally
        {
            await first.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(second);
        }
    }

    [Fact]
    public async Task An_account_without_createrole_is_told_so_and_not_that_another_account_created_the_role()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R5-X05: PostgreSQL refuses to create a role that does not exist yet with the same 42501 as to change
        // another account's, and the message named an account that had created it.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        await setup.ExecuteAsync($"ALTER ROLE \"{account}\" NOCREATEROLE", cancellationToken);
        var (organization, admin, _) = setup.Organization(account);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.CreateAsync(organization, cancellationToken));

        Assert.Contains($"may not create the role {OrganizationDatabases.OwnerRole(organization.DatabaseName)}", refusal.Message, StringComparison.Ordinal);
        Assert.Contains($"ALTER ROLE \"{account}\" CREATEROLE", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("ConnectionStrings:Administration", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("another account", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ADMIN OPTION", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_application_role_creates_nothing_in_a_database_brought_from_an_older_server()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Reviews R2-A01, R2-A02: pg_upgrade from PostgreSQL 14 or older leaves the schema public to the superuser, with
        // CREATE for PUBLIC. An account of its own stands for that superuser here: neither the organization's owner nor the
        // administration account may change the schema, which is all that matters.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var superuser = await setup.CreateAccountAsync("postgres", cancellationToken);
        var (organization, admin, databases) = setup.Organization(account);
        var database = organization.DatabaseName;
        var (owner, app) = (OrganizationDatabases.OwnerRole(database), OrganizationDatabases.AppRole(database));
        var mayCreate = $"SELECT has_schema_privilege('{app}', 'public', 'CREATE')";
        var mayCreateSchemas = $"SELECT has_database_privilege('{app}', current_database(), 'CREATE')";
        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
            await using var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
            await asOwner.OpenAsync(cancellationToken);

            // While the schema is the database owner's, the start takes the grants back, the database's too.
            await ExecuteAsync(asOwner, $"GRANT CREATE ON SCHEMA public TO PUBLIC, \"{app}\"; GRANT CREATE ON DATABASE \"{database}\" TO PUBLIC, \"{app}\"", cancellationToken);
            Assert.True(await ScalarAsync<bool>(asOwner, mayCreate, cancellationToken));
            Assert.True(await ScalarAsync<bool>(asOwner, mayCreateSchemas, cancellationToken));
            await admin.RepairAsync(organization, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, mayCreate, cancellationToken));
            Assert.False(await ScalarAsync<bool>(asOwner, mayCreateSchemas, cancellationToken));

            // The state pg_upgrade leaves.
            await setup.ExecuteAsync($"GRANT \"{superuser}\" TO \"{owner}\"", cancellationToken);
            await ExecuteAsync(asOwner, $"GRANT CONNECT, CREATE ON DATABASE \"{database}\" TO \"{superuser}\" WITH GRANT OPTION", cancellationToken);
            await ExecuteAsync(asOwner, $"ALTER SCHEMA public OWNER TO \"{superuser}\"", cancellationToken);
            await setup.ExecuteAsync($"REVOKE \"{superuser}\" FROM \"{owner}\"", cancellationToken);
            await using var asSuperuser = new NpgsqlConnection(setup.ConnectionStringOf(superuser, database));
            await asSuperuser.OpenAsync(cancellationToken);
            await ExecuteAsync(asSuperuser, $"REVOKE ALL ON SCHEMA public FROM \"{owner}\", \"{app}\"; GRANT USAGE, CREATE ON SCHEMA public TO PUBLIC", cancellationToken);

            // The organization is refused at its preparation and after a migration, with the statements that repair it.
            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            Assert.True(await ScalarAsync<bool>(asOwner, mayCreate, cancellationToken));
            await Assert.ThrowsAsync<InvalidOperationException>(() => admin.MigrateAsync(organization, cancellationToken));
            var remedy = $"GRANT USAGE, CREATE ON SCHEMA public TO \"{owner}\"; GRANT USAGE ON SCHEMA public TO \"{app}\"; REVOKE CREATE ON SCHEMA public FROM PUBLIC, \"{app}\";";
            Assert.Contains($"in the database {database}: {remedy}", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("docs/DEPLOYMENT.md", refusal.Message, StringComparison.Ordinal);

            // Only PUBLIC's grant taken away (what one would do by hand): the roles lack what they need, the same remedy.
            await ExecuteAsync(asSuperuser, "REVOKE ALL ON SCHEMA public FROM PUBLIC", cancellationToken);
            refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            Assert.Contains(remedy, refusal.Message, StringComparison.Ordinal);

            await ExecuteAsync(asSuperuser, remedy, cancellationToken);
            await admin.RepairAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, mayCreate, cancellationToken));
            Assert.True(await ScalarAsync<bool>(asOwner, $"SELECT has_schema_privilege('{app}', 'public', 'USAGE') AND has_table_privilege('{app}', 'organization_units', 'UPDATE')", cancellationToken));

            // A grant on the database by another account survives the revocation: refused, with its grantor named.
            await ExecuteAsync(asSuperuser, $"GRANT CREATE ON DATABASE \"{database}\" TO \"{app}\"", cancellationToken);
            refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            remedy = $"SET ROLE {superuser}; REVOKE CREATE ON DATABASE {database} FROM {app}; RESET ROLE;";
            Assert.Contains(remedy, refusal.Message, StringComparison.Ordinal);
            await ExecuteAsync(asSuperuser, remedy, cancellationToken);
            await admin.RepairAsync(organization, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, mayCreateSchemas, cancellationToken));
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(superuser);
            await setup.DropAccountAsync(account);
        }
    }

    [Fact]
    public async Task What_an_application_role_created_while_it_could_refuses_the_organization_until_it_is_removed()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-B01: taking CREATE away left what the role had made with it — a function in public, a schema named like
        // the owner, first in the owner's search path —, and the next migration ran it with the owner's rights.
        // Connections of its own beside the slots' pools (see above).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var (organization, admin, databases) = setup.Organization(account);
        var database = organization.DatabaseName;
        var (owner, app) = (OrganizationDatabases.OwnerRole(database), OrganizationDatabases.AppRole(database));

        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);

            await using var asOwner = new NpgsqlConnection(databases.OwnerConnectionStringOf(organization));
            await asOwner.OpenAsync(cancellationToken);
            await using var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
            await asApp.OpenAsync(cancellationToken);

            // The administration account is a member of both roles, so it removes what a superuser would.
            await using var asAdministrator = new NpgsqlConnection(setup.ConnectionStringOf(account, database));
            await asAdministrator.OpenAsync(cancellationToken);
            Assert.Equal("public", await ScalarAsync<string>(asOwner, "SHOW search_path", cancellationToken));
            Assert.Equal("public", await ScalarAsync<string>(asApp, "SHOW search_path", cancellationToken));

            // The right, what was made with it, and the right taken away again.
            await ExecuteAsync(asOwner, $"GRANT CREATE ON SCHEMA public TO \"{app}\"; GRANT CREATE ON DATABASE \"{database}\" TO \"{app}\"", cancellationToken);
            await ExecuteAsync(
                asApp,
                $"""
                CREATE FUNCTION public.odc_probe(value text) RETURNS text LANGUAGE sql AS 'SELECT value';
                CREATE SCHEMA "{owner}";
                CREATE TABLE "{owner}".members (id int);
                """,
                cancellationToken);
            await ExecuteAsync(asOwner, $"REVOKE CREATE ON SCHEMA public FROM \"{app}\"; REVOKE CREATE ON DATABASE \"{database}\" FROM \"{app}\"", cancellationToken);

            // Refused at the preparation and before a migration, with every object and its statement, the schema last.
            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            var migration = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.MigrateAsync(organization, cancellationToken));

            // PostgreSQL names a routine with the schema of every argument's type, whatever the search path is.
            var remedy = $"DROP TABLE IF EXISTS {owner}.members; DROP ROUTINE IF EXISTS public.odc_probe(pg_catalog.text); DROP SCHEMA IF EXISTS {owner};";
            foreach (var message in new[] { refusal.Message, migration.Message })
            {
                Assert.Contains($"{app} owns objects in the database {database} (3 in all", message, StringComparison.Ordinal);
                Assert.Contains("function public.odc_probe(pg_catalog.text)", message, StringComparison.Ordinal);
                Assert.Contains($"schema {owner}", message, StringComparison.Ordinal);
                Assert.Contains(remedy, message, StringComparison.Ordinal);
            }

            await ExecuteAsync(asAdministrator, remedy, cancellationToken);
            await admin.RepairAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);

            // What needs no right at all and nothing runs — a large object, a default privilege — refuses nothing (review
            // R2-D02: any session of the role stopped the organization with either): a warning names them with the
            // statements; a default privilege goes once it is the built-in one again.
            await ExecuteAsync(asApp, "SELECT lo_create(0); ALTER DEFAULT PRIVILEGES GRANT SELECT ON TABLES TO PUBLIC", cancellationToken);
            var logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
            var warnings = InertWarnings(setup.Log.Messages.Skip(logged));
            Assert.NotEmpty(warnings);
            Assert.All(warnings, warning => Assert.Contains($"{app} owns large objects or default privileges in the database {database} (2 in all", warning, StringComparison.Ordinal));
            Assert.Contains("default acl", warnings[0], StringComparison.Ordinal);
            Assert.Contains("large object", warnings[0], StringComparison.Ordinal);
            await ExecuteAsync(asAdministrator, WarnedStatementsOf(warnings[0]), cancellationToken);
            logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            Assert.Empty(InertWarnings(setup.Log.Messages.Skip(logged)));

            // Another schema where the role may create, through PUBLIC: refused with the statement of its grantor.
            await ExecuteAsync(asOwner, "CREATE SCHEMA odc_extra; GRANT CREATE ON SCHEMA odc_extra TO PUBLIC", cancellationToken);
            refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            remedy = $"SET ROLE {owner}; REVOKE CREATE ON SCHEMA odc_extra FROM PUBLIC; RESET ROLE;";
            Assert.Contains(remedy, refusal.Message, StringComparison.Ordinal);
            await ExecuteAsync(asAdministrator, remedy, cancellationToken);
            await admin.RepairAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(account);
        }
    }

    [Fact]
    public async Task The_statements_of_a_refusal_run_nothing_the_application_role_left_behind()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-D01: the advised lo_unlink(16400) took an integer, so a planted public.lo_unlink(integer) fitted the
        // call better than the system's own, which takes an oid, and ran as whoever followed the advice.
        // Connections of its own beside the slots' pools (see above).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var (organization, admin, databases) = setup.Organization(account);
        var database = organization.DatabaseName;
        var app = OrganizationDatabases.AppRole(database);

        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);

            await using var asOwner = new NpgsqlConnection(databases.OwnerConnectionStringOf(organization));
            await asOwner.OpenAsync(cancellationToken);
            await using var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
            await asApp.OpenAsync(cancellationToken);

            // The administration account stands for the superuser who follows the advice: its session has public on its
            // search path, as a superuser's has.
            await using var asAdministrator = new NpgsqlConnection(setup.ConnectionStringOf(account, database));
            await asAdministrator.OpenAsync(cancellationToken);
            Assert.Contains("public", await ScalarAsync<string>(asAdministrator, "SHOW search_path", cancellationToken), StringComparison.Ordinal);

            await ExecuteAsync(asOwner, $"GRANT CREATE ON SCHEMA public TO \"{app}\"", cancellationToken);
            await ExecuteAsync(asApp, "CREATE FUNCTION public.lo_unlink(value integer) RETURNS integer LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'planted function ran'; END $$", cancellationToken);
            await ExecuteAsync(asApp, "SELECT lo_create(0)", cancellationToken);
            await ExecuteAsync(asOwner, $"REVOKE CREATE ON SCHEMA public FROM \"{app}\"", cancellationToken);

            // The function refuses the organization; the large object is only warned of (review R2-D02).
            var logged = setup.Log.Messages.Count;
            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            Assert.Contains("(1 in all", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("function public.lo_unlink(integer)", refusal.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("large object", refusal.Message, StringComparison.Ordinal);
            var warning = InertWarnings(setup.Log.Messages.Skip(logged))[0];

            // Both lists begin with the system's schema alone, name its function by its schema and give the path back.
            foreach (var statements in new[] { WarnedStatementsOf(warning), StatementsOf(refusal.Message) })
            {
                Assert.StartsWith("SET search_path = pg_catalog; ", statements, StringComparison.Ordinal);
                Assert.EndsWith(" RESET search_path;", statements, StringComparison.Ordinal);
            }

            Assert.Contains("SELECT pg_catalog.lo_unlink(", WarnedStatementsOf(warning), StringComparison.Ordinal);

            // The large object is removed while the planted function still stands: it does not run.
            await ExecuteAsync(asAdministrator, WarnedStatementsOf(warning), cancellationToken);
            Assert.Equal(0L, await ScalarAsync<long>(asAdministrator, "SELECT count(*) FROM pg_catalog.pg_largeobject_metadata", cancellationToken));
            Assert.Contains("public", await ScalarAsync<string>(asAdministrator, "SHOW search_path", cancellationToken), StringComparison.Ordinal);

            await ExecuteAsync(asAdministrator, StatementsOf(refusal.Message), cancellationToken);
            logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            Assert.Empty(InertWarnings(setup.Log.Messages.Skip(logged)));

            // Many harmless objects hide no function from whoever reads the refusal: they are not on its list at all,
            // and their own names at most ten of them.
            await ExecuteAsync(asOwner, $"GRANT CREATE ON SCHEMA public TO \"{app}\"", cancellationToken);
            await ExecuteAsync(asApp, "CREATE FUNCTION public.odc_probe() RETURNS integer LANGUAGE sql AS 'SELECT 1'", cancellationToken);
            await ExecuteAsync(asApp, "SELECT lo_create(0) FROM generate_series(1, 11)", cancellationToken);
            await ExecuteAsync(asOwner, $"REVOKE CREATE ON SCHEMA public FROM \"{app}\"", cancellationToken);
            logged = setup.Log.Messages.Count;
            refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.RepairAsync(organization, cancellationToken));
            Assert.Contains("(1 in all", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("function public.odc_probe()", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("(11 in all, at most 10 named)", InertWarnings(setup.Log.Messages.Skip(logged))[0], StringComparison.Ordinal);
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(account);
        }
    }

    [Fact]
    public async Task What_another_account_left_within_the_reach_of_a_bare_name_is_named_and_refuses_nothing()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-D03: only the application role's objects refuse a database. A function of another account in the
        // schema public — here the administration account's, which may create there as a member of the owner's role — is
        // named in a warning.
        // Connections of its own beside the slots' pools (see above).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var (organization, admin, _) = setup.Organization(account);
        var database = organization.DatabaseName;
        const string Warned = "holds functions, operators or types of other accounts";

        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
            await using var asAdministrator = new NpgsqlConnection(setup.ConnectionStringOf(account, database));
            await asAdministrator.OpenAsync(cancellationToken);

            var logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            Assert.DoesNotContain(setup.Log.Messages.Skip(logged), message => message.Contains(Warned, StringComparison.Ordinal));

            await ExecuteAsync(asAdministrator, "CREATE FUNCTION public.odc_theirs_probe() RETURNS integer LANGUAGE sql AS 'SELECT 1'", cancellationToken);
            logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);
            var warnings = setup.Log.Messages.Skip(logged).Where(message => message.Contains(Warned, StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(warnings);
            Assert.All(warnings, warning => Assert.Contains($"The schema public of the database {database} holds functions, operators or types of other accounts (1 in all, at most 10 named): function public.odc_theirs_probe() of {account}.", warning, StringComparison.Ordinal));

            await ExecuteAsync(asAdministrator, "DROP FUNCTION public.odc_theirs_probe()", cancellationToken);
            logged = setup.Log.Messages.Count;
            await admin.RepairAsync(organization, cancellationToken);
            Assert.DoesNotContain(setup.Log.Messages.Skip(logged), message => message.Contains(Warned, StringComparison.Ordinal));
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(account);
        }
    }

    [Fact]
    public async Task The_application_role_only_reads_the_history_and_a_suspension_empties_only_the_organizations_pools()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Connections of its own beside the slots' pools (see above).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var (organization, admin, databases) = setup.Organization(null);

        // A pool of this process in another database: it stands for the master's, the log's and the other organizations'.
        var bystander = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", ApplicationName = "odc-bystander-" + Guid.NewGuid().ToString("N")[..10], Timeout = 60 }.ConnectionString;
        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            await admin.MigrateAsync(organization, cancellationToken);

            // Which passwords the roles accept (review R4-X07: an interrupted rotation is settled by it, so only a refused
            // password answers no). A locked role accepted its password; a server without a free connection for the role
            // says nothing, and nothing is decided on its answer.
            var (ownerPassword, appPassword) = (
                new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)).Password!,
                new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(organization)).Password!);
            var role = OrganizationDatabases.AppRole(organization.DatabaseName);
            organization.Activate();
            Assert.True(await admin.SignInWithAsync(organization, ownerPassword, appPassword, cancellationToken));
            Assert.False(await admin.SignInWithAsync(organization, ownerPassword + "x", appPassword, cancellationToken));
            Assert.False(await admin.SignInWithAsync(organization, ownerPassword, appPassword + "x", cancellationToken));
            await setup.ExecuteAsync($"ALTER ROLE \"{role}\" NOLOGIN", cancellationToken);
            Assert.True(await admin.SignInWithAsync(organization, ownerPassword, appPassword, cancellationToken));
            await setup.ExecuteAsync($"ALTER ROLE \"{role}\" LOGIN CONNECTION LIMIT 0", cancellationToken);
            var undecided = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SignInWithAsync(organization, ownerPassword, appPassword, cancellationToken));
            Assert.Contains("53300", undecided.Message, StringComparison.Ordinal);

            // Every start repairs the privileges of a database that has its tables: the grants and the revocations at once
            // (review R5-07), so the history and the trail are never writable in between.
            await admin.RepairAsync(organization, cancellationToken);

            // Audit DB-11: whoever got a role's password could leave settings behind for its every later session; a start
            // forgets them, for one database too, and sets the cabinet's own again.
            await setup.ExecuteAsync($"ALTER ROLE \"{role}\" SET search_path = pg_temp, public", cancellationToken);
            await setup.ExecuteAsync($"ALTER ROLE \"{role}\" SET statement_timeout = 0", cancellationToken);
            await setup.ExecuteAsync($"ALTER ROLE \"{role}\" IN DATABASE \"{organization.DatabaseName}\" SET idle_in_transaction_session_timeout = 0", cancellationToken);
            await admin.RepairAsync(organization, cancellationToken);
            Assert.Equal(
                "idle_in_transaction_session_timeout=1min,search_path=public,statement_timeout=2min",
                await setup.ScalarAsync<string>(
                    "SELECT string_agg(c, ',' ORDER BY c) FROM pg_db_role_setting s JOIN pg_roles r ON r.oid = s.setrole CROSS JOIN LATERAL unnest(s.setconfig) c WHERE r.rolname = @name",
                    cancellationToken,
                    ("name", role)));

            var app = databases.ConnectionStringOf(organization);
            int before;
            await using (var connection = new NpgsqlConnection(app))
            {
                await connection.OpenAsync(cancellationToken);
                before = await ScalarAsync<int>(connection, "SELECT pg_backend_pid()", cancellationToken);

                // The history only read: a forged or a deleted migration would make the organization unavailable at a start.
                Assert.True(await ScalarAsync<long>(connection, "SELECT count(*) FROM \"__EFMigrationsHistory\"", cancellationToken) > 0);
                string[] writes =
                [
                    "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_Forged', '99.0.0')",
                    "UPDATE \"__EFMigrationsHistory\" SET product_version = '99.0.0'",
                    "DELETE FROM \"__EFMigrationsHistory\"",
                    "TRUNCATE \"__EFMigrationsHistory\"",
                ];
                foreach (var statement in writes)
                {
                    var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, statement, cancellationToken));
                    Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
                }

                // The trail read and added to, nothing more (the trigger aside: the privileges themselves are gone).
                await ExecuteAsync(connection, "INSERT INTO audit_entries (id, occurred_at, action, details) VALUES (gen_random_uuid(), now(), 'users.created', 'Запис')", cancellationToken);
                Assert.False(await ScalarAsync<bool>(connection, "SELECT has_table_privilege(current_user, 'audit_entries', 'UPDATE') OR has_table_privilege(current_user, 'audit_entries', 'DELETE') OR has_table_privilege(current_user, 'audit_entries', 'TRUNCATE')", cancellationToken));
                Assert.True(await ScalarAsync<bool>(connection, "SELECT has_table_privilege(current_user, 'organization_units', 'UPDATE') AND has_table_privilege(current_user, 'organization_units', 'DELETE')", cancellationToken));
            }

            int other;
            await using (var connection = new NpgsqlConnection(bystander))
            {
                await connection.OpenAsync(cancellationToken);
                other = await ScalarAsync<int>(connection, "SELECT pg_backend_pid()", cancellationToken);
            }

            // A suspension empties the organization's pool and no other (review R5-10: every pool of the process went).
            await admin.LockAsync(organization, cancellationToken);
            await using (var connection = new NpgsqlConnection(bystander))
            {
                await connection.OpenAsync(cancellationToken);
                Assert.Equal(other, await ScalarAsync<int>(connection, "SELECT pg_backend_pid()", cancellationToken));
            }

            // After the resumption the organization's pool opens a new connection, never the one the suspension ended.
            await admin.UnlockAsync(organization, cancellationToken);
            await using (var connection = new NpgsqlConnection(app))
            {
                await connection.OpenAsync(cancellationToken);
                Assert.NotEqual(before, await ScalarAsync<int>(connection, "SELECT pg_backend_pid()", cancellationToken));
            }
        }
        finally
        {
            await using (var connection = new NpgsqlConnection(bystander))
            {
                NpgsqlConnection.ClearPool(connection);
            }

            await admin.DropAsync(organization, CancellationToken.None);
        }
    }

    /// <summary>
    /// The statements a refusal of an application role's objects names.
    /// </summary>
    /// <param name="message">The refusal.</param>
    /// <returns>The statements.</returns>
    private static string StatementsOf(string message)
    {
        const string Before = "when one still needs another): ";
        var start = message.IndexOf(Before, StringComparison.Ordinal) + Before.Length;
        return message[start..message.IndexOf(" Then start again", StringComparison.Ordinal)];
    }

    /// <summary>
    /// The warnings of what an application role owns and nothing runs (review R2-D02).
    /// </summary>
    /// <param name="messages">What was logged.</param>
    /// <returns>The warnings.</returns>
    private static List<string> InertWarnings(IEnumerable<string> messages)
        => [.. messages.Where(message => message.Contains("owns large objects or default privileges", StringComparison.Ordinal))];

    /// <summary>
    /// The statements such a warning names.
    /// </summary>
    /// <param name="warning">The warning.</param>
    /// <returns>The statements.</returns>
    private static string WarnedStatementsOf(string warning)
    {
        const string Before = "let a superuser run in that database: ";
        return warning[(warning.IndexOf(Before, StringComparison.Ordinal) + Before.Length)..];
    }

    /// <summary>
    /// Runs a statement.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Reads one value.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The value.</returns>
    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync(cancellationToken))!, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The server of the tests, a connection to it with the configured account and the accounts a test creates.
    /// </summary>
    /// <param name="configured">The connection string of the server.</param>
    private sealed class Setup(string configured) : IAsyncDisposable
    {
        /// <summary>
        /// The accounts created and not yet dropped.
        /// </summary>
        private readonly List<string> _accounts = [];

        /// <summary>
        /// The connection of the configured account to the server's <c>postgres</c> database.
        /// </summary>
        private readonly NpgsqlConnection _connection = new(new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Pooling = false, Timeout = 60 }.ConnectionString);

        /// <summary>
        /// The names given so far (a run of the same test must not meet its own leftovers).
        /// </summary>
        private readonly string _suffix = Guid.NewGuid().ToString("N")[..10];

        /// <summary>
        /// The secrets of the organizations the tests create.
        /// </summary>
        private readonly OrganizationSecrets _secrets = new(new EphemeralDataProtectionProvider());

        /// <summary>
        /// Gets what the database administrations of this setup logged.
        /// </summary>
        public RecordingLogger<OrganizationDatabaseAdmin> Log { get; } = new();

        /// <summary>
        /// Opens the connection.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        public Task OpenAsync(CancellationToken cancellationToken) => _connection.OpenAsync(cancellationToken);

        /// <summary>
        /// Creates an account that may only create databases and roles, as the operator would for the application.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The account's name.</returns>
        public Task<string> CreateAccountAsync(CancellationToken cancellationToken) => CreateAccountAsync("admin", cancellationToken);

        /// <summary>
        /// Creates an account like <see cref="CreateAccountAsync(CancellationToken)"/> that stands for something else.
        /// </summary>
        /// <param name="kind">What it stands for (a part of its name).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The account's name.</returns>
        public async Task<string> CreateAccountAsync(string kind, CancellationToken cancellationToken)
        {
            var name = $"odc_t_{kind}_{_suffix}";
            await ExecuteAsync($"CREATE ROLE \"{name}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AccountPassword}'", cancellationToken);
            _accounts.Add(name);
            return name;
        }

        /// <summary>
        /// The connection of an account the test created.
        /// </summary>
        /// <param name="account">The account.</param>
        /// <param name="database">The database.</param>
        /// <returns>The connection string (no pool).</returns>
        public string ConnectionStringOf(string account, string database)
            => new NpgsqlConnectionStringBuilder(configured) { Database = database, Username = account, Password = AccountPassword, Pooling = false, Timeout = 60 }.ConnectionString;

        /// <summary>
        /// Builds an organization (state Creating, with the passwords of its roles) and the database administration of an
        /// account.
        /// </summary>
        /// <param name="account">The administration account (null: the configured one).</param>
        /// <param name="like">An organization to administer again (null: a new one).</param>
        /// <returns>The organization, its administration and its connections.</returns>
        public (Organization Organization, OrganizationDatabaseAdmin Admin, OrganizationDatabases Databases) Organization(string? account, Organization? like = null)
        {
            var id = like?.Id ?? Guid.NewGuid();
            var database = like?.DatabaseName ?? $"odc_t_master_org_{_suffix}";
            var organization = like ?? new Organization(id, "T" + _suffix, "Test " + _suffix, database);
            if (like is null)
            {
                organization.BeginCreation(_secrets.ProtectPassword(id, "owner-" + _suffix + "-Aa1"), _secrets.ProtectPassword(id, "app-" + _suffix + "-Aa1"), _secrets.ProtectFileKey(OrganizationSecrets.OwnerOf(id), new byte[32]));
            }

            // Timeout: while the whole suite runs, the server starts its connections slowly (a process each on Windows).
            var administration = new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Timeout = 60 };
            if (account is not null)
            {
                administration.Username = account;
                administration.Password = AccountPassword;
            }

            var master = new NpgsqlConnectionStringBuilder(configured) { Database = "odc_t_master", Timeout = 60 }.ConnectionString;
            var databases = new OrganizationDatabases(master, _secrets, Options.Create(new OrganizationOptions()), administration.ConnectionString);
            return (organization, new OrganizationDatabaseAdmin(databases, _secrets, Log), databases);
        }

        /// <summary>
        /// Runs a statement as the configured account.
        /// </summary>
        /// <param name="sql">The statement.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        public async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(sql, _connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Reads one value as the configured account.
        /// </summary>
        /// <typeparam name="T">The value's type.</typeparam>
        /// <param name="sql">The query.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="parameters">Its parameters.</param>
        /// <returns>The value.</returns>
        public async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
        {
            await using var command = new NpgsqlCommand(sql, _connection);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            return (T)Convert.ChangeType((await command.ExecuteScalarAsync(cancellationToken))!, typeof(T), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Drops an account (after its organization is gone).
        /// </summary>
        /// <param name="account">The account.</param>
        /// <returns>A task.</returns>
        public async Task DropAccountAsync(string account)
        {
            await ExecuteAsync($"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
            _accounts.Remove(account);
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            foreach (var account in _accounts.ToList())
            {
                await DropAccountAsync(account);
            }

            await _connection.DisposeAsync();
        }
    }
}
