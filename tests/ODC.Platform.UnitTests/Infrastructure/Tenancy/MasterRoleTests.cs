using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The master database's application role on a real server (review R5-Q05): a master migrated by an owner that holds only
/// <c>CREATEDB</c> and <c>CREATEROLE</c> (as in production), its role created and repaired the way every start does it,
/// and what the role may do there — the data, but neither a change of the platform's audit trail (not even with a forged
/// archiving entry) nor DDL nor the migrations' history, neither a change of the Data Protection key ring or the platform's
/// secrets (review R2-X02) nor anything of the log or another table outside the master's model (review R2-X01). An
/// existing role with powers, one that belongs to the owner and one that keeps a privilege it must not are refused.
/// </summary>
[Collection(DatabaseAccountsCollection.Name)]
public sealed class MasterRoleTests
{
    /// <summary>
    /// The owner account's password (it exists for the length of the test).
    /// </summary>
    private const string OwnerPassword = "Master-Owner-Test-1";

    /// <summary>
    /// The administration account's password (it exists for the length of the test).
    /// </summary>
    private const string AdministratorPassword = "Master-Administration-Test-1";

    [Fact]
    public async Task The_master_is_served_by_a_role_that_cannot_change_the_platforms_trail()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Connections of its own beside the parallel classes' pools (AdministrationAccountTests): give those back first.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var account = $"odc_t_mowner_{suffix}";
        var administrator = $"odc_t_madmin_{suffix}";
        var database = $"odc_t_m_{suffix}";
        var app = MasterDatabase.ApplicationRoleOf(database);
        var group = $"odc_t_mgroup_{suffix}";
        var stranger = $"odc_t_mstranger_{suffix}";
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());

        // Commands get five minutes: on a run that builds the test databases first, the server creates them one after
        // another while this test creates and drops a database of its own (the default 30 s cut it off, the cleanup too).
        await using var setup = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString);
        await setup.OpenAsync(cancellationToken);

        // The owner and the administration account apart, as in production with ConnectionStrings:Administration: the
        // account that creates a role is a member of it (PostgreSQL 16+ grants the creator the admin option), so an owner
        // that created the role could never have it as a member of its own role (a membership cycle is refused).
        await ExecuteAsync(setup, $"CREATE ROLE \"{account}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{OwnerPassword}'", cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{administrator}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AdministratorPassword}'", cancellationToken);
        var administration = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Username = administrator, Password = AdministratorPassword, Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString;
        await using var asAdministrator = new NpgsqlConnection(administration);
        await asAdministrator.OpenAsync(cancellationToken);
        var master = Master(account, OwnerPassword, database);
        var ownerConnectionString = master.OwnerConnectionString;

        try
        {
            var admin = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration), secrets);
            await using (var owner = master.OwnerContext(TimeSpan.FromMinutes(10)))
            {
                await owner.Database.MigrateAsync(cancellationToken);
            }

            // A role of that name with a power is refused, not changed.
            await ExecuteAsync(asAdministrator, $"CREATE ROLE \"{app}\" LOGIN CREATEDB", cancellationToken);
            var powerful = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.EnsureMasterRoleAsync(master, 12, cancellationToken));
            Assert.Contains("CREATEDB", powerful.Message, StringComparison.Ordinal);
            await ExecuteAsync(asAdministrator, $"DROP ROLE \"{app}\"", cancellationToken);

            // Created with the limit, no power, and it signs in with the derived password; a second run changes nothing.
            await PrepareAsync(admin, master, cancellationToken);
            Assert.Equal(12, await ScalarAsync<int>(setup, "SELECT rolconnlimit FROM pg_roles WHERE rolname = @a", cancellationToken, app));
            Assert.False(await ScalarAsync<bool>(setup, "SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls OR NOT rolcanlogin FROM pg_roles WHERE rolname = @a", cancellationToken, app));
            Assert.True(await CanConnectAsync(master.ApplicationConnectionString, cancellationToken));

            // The log the sink creates as the owner at any time (in the master without ConnectionStrings:Logs), here with
            // the default privileges an earlier version gave the role: the next grants take them back.
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString))
            {
                await asOwner.OpenAsync(cancellationToken);
                await ExecuteAsync(asOwner, $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO \"{app}\"", cancellationToken);
                await ExecuteAsync(asOwner, "CREATE TABLE logs (timestamp timestamptz, level varchar(50), message text)", cancellationToken);
            }

            await PrepareAsync(admin, master, cancellationToken);
            Assert.True(await CanConnectAsync(master.ApplicationConnectionString, cancellationToken));

            // A table the owner creates after the grants gives the role nothing: no default privileges are left.
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString))
            {
                await asOwner.OpenAsync(cancellationToken);
                await ExecuteAsync(asOwner, "CREATE TABLE logs_later (message text)", cancellationToken);
            }

            // A password that no longer signs in is set again.
            await ExecuteAsync(asAdministrator, $"ALTER ROLE \"{app}\" PASSWORD 'something-else-1'", cancellationToken);
            Assert.False(await CanConnectAsync(master.ApplicationConnectionString, cancellationToken));
            await PrepareAsync(admin, master, cancellationToken);
            Assert.True(await CanConnectAsync(master.ApplicationConnectionString, cancellationToken));

            // A new owner's password derives a new application password, which the next start sets.
            await ExecuteAsync(setup, $"ALTER ROLE \"{account}\" PASSWORD '{OwnerPassword}-2'", cancellationToken);
            var rotated = Master(account, OwnerPassword + "-2", database);
            ownerConnectionString = rotated.OwnerConnectionString;
            var rotatedAdmin = new OrganizationDatabaseAdmin(new OrganizationDatabases(rotated.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration), secrets);
            Assert.NotEqual(master.ApplicationPassword, rotated.ApplicationPassword);
            await PrepareAsync(rotatedAdmin, rotated, cancellationToken);
            Assert.True(await CanConnectAsync(rotated.ApplicationConnectionString, cancellationToken));
            Assert.False(await CanConnectAsync(master.ApplicationConnectionString, cancellationToken));

            await using var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(rotated.ApplicationConnectionString) { Pooling = false }.ConnectionString);
            await asApp.OpenAsync(cancellationToken);
            Assert.Equal(app, await ScalarAsync<string>(asApp, "SELECT current_user::text", cancellationToken));

            // The trail: read and added to, never changed, truncated or deleted from.
            await ExecuteAsync(asApp, "INSERT INTO audit_entries (id, occurred_at, action, details) VALUES (gen_random_uuid(), now() - interval '1 year', 'users.created', 'Давній запис')", cancellationToken);
            Assert.Equal(1L, await ScalarAsync<long>(asApp, "SELECT count(*) FROM audit_entries WHERE details = 'Давній запис'", cancellationToken));
            foreach (var statement in (string[])["UPDATE audit_entries SET details = 'x'", "DELETE FROM audit_entries", "TRUNCATE audit_entries"])
            {
                await AssertRefusedAsync(asApp, statement, cancellationToken);
            }

            // An archiving entry of its own transaction proves nothing: the deletion is refused and nothing goes.
            await using (var transaction = await asApp.BeginTransactionAsync(cancellationToken))
            {
                await ExecuteAsync(asApp, "INSERT INTO audit_entries (id, occurred_at, action, entity_id, details) VALUES (gen_random_uuid(), now(), 'audit.archived', now()::text, 'Підроблене архівування')", cancellationToken);
                await AssertRefusedAsync(asApp, "DELETE FROM audit_entries WHERE details = 'Давній запис'", cancellationToken);
                await transaction.RollbackAsync(cancellationToken);
            }

            Assert.Equal(1L, await ScalarAsync<long>(asApp, "SELECT count(*) FROM audit_entries WHERE details = 'Давній запис'", cancellationToken));

            // Nor does it move the chain's head: a checkpoint of an archive or an acceptance is the owner's alone (DB-08).
            foreach (var kind in (string[])["Archive", "Accepted"])
            {
                await AssertRefusedAsync(asApp, $"INSERT INTO audit_checkpoints (id, kind, sequence, hash, created_at, key_id, seal) VALUES (gen_random_uuid(), '{kind}', 1000, '\\x00', now(), 'x', '\\x00')", cancellationToken);
            }

            // No DDL, no writing of the migrations' history; the data of the other tables (and their sequences) as usual.
            await AssertRefusedAsync(asApp, "CREATE TABLE intruder (x int)", cancellationToken);
            await AssertRefusedAsync(asApp, "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_Forged', '99.0.0')", cancellationToken);
            Assert.True(await ScalarAsync<long>(asApp, "SELECT count(*) FROM \"__EFMigrationsHistory\"", cancellationToken) > 0);
            await ExecuteAsync(asApp, "UPDATE users SET user_name = user_name WHERE false", cancellationToken);
            await ExecuteAsync(asApp, "DELETE FROM users WHERE false", cancellationToken);

            // The key ring and the platform's secrets only read and added to (review R2-X02): a changed key would forge a
            // session key, a removed one destroy what it protects.
            var key = await ScalarAsync<int>(asApp, "INSERT INTO data_protection_keys (friendly_name, xml) VALUES ('test', '<key/>') RETURNING id", cancellationToken);
            Assert.Equal(1L, await ScalarAsync<long>(asApp, $"SELECT count(*) FROM data_protection_keys WHERE id = {key}", cancellationToken));
            await ExecuteAsync(asApp, "INSERT INTO platform_secrets (name, value, created_at) VALUES ('test', 'secret', now())", cancellationToken);
            string[] changes =
            [
                $"UPDATE data_protection_keys SET friendly_name = 'changed' WHERE id = {key}",
                $"DELETE FROM data_protection_keys WHERE id = {key}",
                "TRUNCATE data_protection_keys",
                "UPDATE platform_secrets SET value = 'changed'",
                "DELETE FROM platform_secrets",
                "TRUNCATE platform_secrets",

                // Review R2-Y05: evidence and decisions are only added, never changed or removed.
                "UPDATE tax_number_confirmations SET confirmed_at = now()",
                "DELETE FROM tax_number_confirmations",
                "TRUNCATE tax_number_confirmations",
                "UPDATE trust_list_approvals SET value = 'changed'",
                "DELETE FROM trust_list_approvals",
                "TRUNCATE trust_list_approvals",
            ];
            foreach (var statement in changes)
            {
                await AssertRefusedAsync(asApp, statement, cancellationToken);
            }

            // The registry (audit DB-01): what the background work records, never what decides where a database is, how it
            // is opened, what its files are encrypted with or that it is deleted; no row is removed.
            await ExecuteAsync(asApp, "UPDATE organizations SET state = state, name = name, schema_version = schema_version, deletion_error = NULL WHERE false", cancellationToken);
            foreach (var column in (string[])["id", "database_name", "owner_password", "app_password", "pending_owner_password", "pending_app_password", "file_key"])
            {
                await AssertRefusedAsync(asApp, $"UPDATE organizations SET {column} = {column}", cancellationToken);
            }

            await AssertRefusedAsync(asApp, "DELETE FROM organizations", cancellationToken);
            await AssertRefusedAsync(asApp, "TRUNCATE organizations", cancellationToken);

            // Audit DB-05: another role of the server (an organization's) does not even connect to the master.
            await ExecuteAsync(asAdministrator, $"CREATE ROLE \"{stranger}\" LOGIN PASSWORD '{AdministratorPassword}'", cancellationToken);
            var asStranger = new NpgsqlConnectionStringBuilder(rotated.OwnerConnectionString) { Username = stranger, Password = AdministratorPassword, Pooling = false }.ConnectionString;
            Assert.True(await CanConnectAsync(asStranger, cancellationToken));
            await rotatedAdmin.AdmitToMasterAsync(rotated, asStranger.Replace(stranger, administrator, StringComparison.Ordinal), cancellationToken);
            Assert.Null(await rotatedAdmin.CloseMasterAsync(rotated, null, cancellationToken));
            Assert.Null(await rotatedAdmin.CloseMasterAsync(rotated, null, cancellationToken));
            Assert.False(await CanConnectAsync(asStranger, cancellationToken));
            Assert.False(await ScalarAsync<bool>(setup, $"SELECT has_database_privilege(@a::name, '{database}', 'CONNECT, TEMPORARY')", cancellationToken, stranger));
            Assert.True(await CanConnectAsync(rotated.OwnerConnectionString, cancellationToken));
            Assert.True(await CanConnectAsync(rotated.ApplicationConnectionString, cancellationToken));
            Assert.True(await CanConnectAsync(new NpgsqlConnectionStringBuilder(administration) { Database = database }.ConnectionString, cancellationToken));

            // The log's own account is let in by the next start.
            await rotatedAdmin.AdmitToMasterAsync(rotated, asStranger, cancellationToken);
            Assert.True(await CanConnectAsync(asStranger, cancellationToken));

            // What the cabinet does there works: rows added (an approval beside an existing one: ON CONFLICT) and read.
            await ExecuteAsync(asApp, "INSERT INTO tax_number_confirmations SELECT * FROM tax_number_confirmations", cancellationToken);
            await ExecuteAsync(asApp, "INSERT INTO trust_list_approvals SELECT * FROM trust_list_approvals ON CONFLICT DO NOTHING", cancellationToken);

            // Nothing of the log, whenever the owner created it, nor of another table outside the model (review R2-X01).
            foreach (var statement in (string[])["SELECT count(*) FROM logs", "INSERT INTO logs (message) VALUES ('x')", "DELETE FROM logs", "SELECT count(*) FROM logs_later", "INSERT INTO logs_later (message) VALUES ('x')"])
            {
                await AssertRefusedAsync(asApp, statement, cancellationToken);
            }

            // A grant the owner cannot take back (to PUBLIC) is refused at the start, naming the table.
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(rotated.OwnerConnectionString) { Pooling = false }.ConnectionString))
            {
                await asOwner.OpenAsync(cancellationToken);
                await ExecuteAsync(asOwner, "GRANT SELECT ON logs TO PUBLIC", cancellationToken);
                var kept = await Assert.ThrowsAsync<InvalidOperationException>(() => rotatedAdmin.GrantMasterAsync(rotated, cancellationToken));
                Assert.Contains("the table logs", kept.Message, StringComparison.Ordinal);
                await ExecuteAsync(asOwner, "REVOKE SELECT ON logs FROM PUBLIC", cancellationToken);
                await ExecuteAsync(asOwner, "GRANT UPDATE ON platform_secrets TO PUBLIC", cancellationToken);
                kept = await Assert.ThrowsAsync<InvalidOperationException>(() => rotatedAdmin.GrantMasterAsync(rotated, cancellationToken));
                Assert.Contains("the table platform_secrets", kept.Message, StringComparison.Ordinal);
                await ExecuteAsync(asOwner, "REVOKE UPDATE ON platform_secrets FROM PUBLIC", cancellationToken);
            }

            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(rotated.OwnerConnectionString) { Pooling = false }.ConnectionString))
            {
                await asOwner.OpenAsync(cancellationToken);
                await ExecuteAsync(asOwner, "GRANT UPDATE (file_key) ON organizations TO PUBLIC", cancellationToken);
                var kept = await Assert.ThrowsAsync<InvalidOperationException>(() => rotatedAdmin.GrantMasterAsync(rotated, cancellationToken));
                Assert.Contains("the columns file_key of the table organizations", kept.Message, StringComparison.Ordinal);
                await ExecuteAsync(asOwner, "REVOKE UPDATE (file_key) ON organizations FROM PUBLIC", cancellationToken);
            }

            await rotatedAdmin.GrantMasterAsync(rotated, cancellationToken);

            // A role that belongs to the owner's role could delete past the trigger: refused.
            await ExecuteAsync(setup, $"GRANT \"{account}\" TO \"{app}\"", cancellationToken);
            var member = await Assert.ThrowsAsync<InvalidOperationException>(() => rotatedAdmin.GrantMasterAsync(rotated, cancellationToken));
            Assert.Contains("member of the owner's role", member.Message, StringComparison.Ordinal);
            await ExecuteAsync(setup, $"REVOKE \"{account}\" FROM \"{app}\"", cancellationToken);
            await rotatedAdmin.GrantMasterAsync(rotated, cancellationToken);

            // So is a member of any other role (review R2-X04), named in the refusal; an operator's command leaves the
            // decision to the start.
            await ExecuteAsync(asAdministrator, $"CREATE ROLE \"{group}\" NOLOGIN", cancellationToken);
            await ExecuteAsync(asAdministrator, $"GRANT \"{group}\" TO \"{app}\"", cancellationToken);
            member = await Assert.ThrowsAsync<InvalidOperationException>(() => rotatedAdmin.GrantMasterAsync(rotated, cancellationToken));
            Assert.Contains($"The role {app} is a member of {group}:", member.Message, StringComparison.Ordinal);
            await rotatedAdmin.GrantMasterAsync(rotated, onlyAdd: true, cancellationToken);
            await ExecuteAsync(asAdministrator, $"REVOKE \"{group}\" FROM \"{app}\"", cancellationToken);
            await rotatedAdmin.GrantMasterAsync(rotated, cancellationToken);
        }
        finally
        {
            // Each by the account that made it (the configured one need not be a superuser: CI's has CREATEROLE only).
            NpgsqlConnection.ClearAllPools();
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(ownerConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 300 }.ConnectionString))
            {
                await asOwner.OpenAsync(CancellationToken.None);
                await TestDatabases.DropAsync(asOwner, database, CancellationToken.None);
            }

            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{app}\"", CancellationToken.None);
            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{group}\"", CancellationToken.None);
            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{stranger}\"", CancellationToken.None);
            await asAdministrator.CloseAsync();
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{administrator}\"", CancellationToken.None);
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
        }
    }

    [Fact]
    public async Task Nobody_but_the_owner_may_create_in_the_masters_schema()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-X04: a database brought from PostgreSQL 14 or older lets PUBLIC create in the schema public, and so the
        // application role. The start takes it back as the schema's owner, and refuses where it is not.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var account = $"odc_t_mowner_{suffix}";
        var administrator = $"odc_t_madmin_{suffix}";
        var database = $"odc_t_m_{suffix}";
        var app = MasterDatabase.ApplicationRoleOf(database);
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        await using var setup = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString);
        await setup.OpenAsync(cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{account}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{OwnerPassword}'", cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{administrator}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AdministratorPassword}'", cancellationToken);
        var administration = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Username = administrator, Password = AdministratorPassword, Pooling = false, Timeout = 60, CommandTimeout = 300 };
        await using var asAdministrator = new NpgsqlConnection(administration.ConnectionString);
        await asAdministrator.OpenAsync(cancellationToken);
        var master = Master(account, OwnerPassword, database);

        try
        {
            var admin = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration.ConnectionString), secrets);
            await using (var owner = master.OwnerContext(TimeSpan.FromMinutes(10)))
            {
                await owner.Database.MigrateAsync(cancellationToken);
            }

            await using var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString);
            await asOwner.OpenAsync(cancellationToken);
            await ExecuteAsync(asOwner, "GRANT CREATE ON SCHEMA public TO PUBLIC", cancellationToken);
            const string MayCreate = "SELECT has_schema_privilege(@a::name, 'public', 'CREATE')";

            // A command before the start's migration takes nothing back; the start does.
            await admin.EnsureMasterRoleAsync(master, 12, onlyAdd: true, cancellationToken);
            await admin.GrantMasterAsync(master, onlyAdd: true, cancellationToken);
            Assert.True(await ScalarAsync<bool>(asOwner, MayCreate, cancellationToken, app));
            await PrepareAsync(admin, master, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, MayCreate, cancellationToken, app));
            Assert.True(await ScalarAsync<bool>(asOwner, MayCreate, cancellationToken, account));

            // The schema of another owner, with the old grant: nothing the master's owner can do, so the start is refused
            // with the statements its owner (here) or a superuser runs.
            await ExecuteAsync(setup, $"GRANT \"{administrator}\" TO \"{account}\"", cancellationToken);
            await ExecuteAsync(asOwner, $"GRANT CREATE ON DATABASE \"{database}\" TO \"{administrator}\"", cancellationToken);
            await ExecuteAsync(asOwner, $"ALTER SCHEMA public OWNER TO \"{administrator}\"", cancellationToken);
            await ExecuteAsync(setup, $"REVOKE \"{administrator}\" FROM \"{account}\"", cancellationToken);
            administration.Database = database;
            await using var asSchemaOwner = new NpgsqlConnection(administration.ConnectionString);
            await asSchemaOwner.OpenAsync(cancellationToken);
            await ExecuteAsync(asSchemaOwner, "GRANT USAGE, CREATE ON SCHEMA public TO PUBLIC", cancellationToken);

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.GrantMasterAsync(master, cancellationToken));
            string[] remedy = [$"GRANT USAGE, CREATE ON SCHEMA public TO \"{account}\"", "REVOKE CREATE ON SCHEMA public FROM PUBLIC"];
            foreach (var statement in remedy)
            {
                Assert.Contains(statement, refused.Message, StringComparison.Ordinal);
                await ExecuteAsync(asSchemaOwner, statement, cancellationToken);
            }

            await admin.GrantMasterAsync(master, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, MayCreate, cancellationToken, app));

            // Review R2-A02: nor schemas in the database. What the owner granted the start takes back (an operator's
            // command does not) …
            const string MayCreateSchemas = "SELECT has_database_privilege(@a::name, current_database(), 'CREATE')";
            await ExecuteAsync(asOwner, $"GRANT CREATE ON DATABASE \"{database}\" TO PUBLIC, \"{app}\"", cancellationToken);
            await admin.GrantMasterAsync(master, onlyAdd: true, cancellationToken);
            Assert.True(await ScalarAsync<bool>(asOwner, MayCreateSchemas, cancellationToken, app));
            await admin.GrantMasterAsync(master, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, MayCreateSchemas, cancellationToken, app));
            Assert.True(await ScalarAsync<bool>(asOwner, MayCreateSchemas, cancellationToken, account));

            // … and another account's grant, which no revocation by the owner touches, refuses the start with the
            // statements that take it back.
            await ExecuteAsync(asOwner, $"GRANT CREATE ON DATABASE \"{database}\" TO \"{administrator}\" WITH GRANT OPTION", cancellationToken);
            await ExecuteAsync(asSchemaOwner, $"GRANT CREATE ON DATABASE \"{database}\" TO \"{app}\"", cancellationToken);
            refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.GrantMasterAsync(master, cancellationToken));
            var statements = $"SET ROLE {administrator}; REVOKE CREATE ON DATABASE {database} FROM {app}; RESET ROLE;";
            Assert.Contains(statements, refused.Message, StringComparison.Ordinal);
            await ExecuteAsync(asSchemaOwner, statements, cancellationToken);
            await admin.GrantMasterAsync(master, cancellationToken);
            Assert.False(await ScalarAsync<bool>(asOwner, MayCreateSchemas, cancellationToken, app));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 300 }.ConnectionString))
            {
                await asOwner.OpenAsync(CancellationToken.None);
                await TestDatabases.DropAsync(asOwner, database, CancellationToken.None);
            }

            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{app}\"", CancellationToken.None);
            await asAdministrator.CloseAsync();
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{administrator}\"", CancellationToken.None);
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
        }
    }

    [Fact]
    public async Task What_the_masters_application_role_created_refuses_the_start_and_an_operators_repair()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-B01: a function or a schema the role made while it held CREATE stayed after the right was taken away
        // and ran with the owner's rights at the next migration.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var account = $"odc_t_mowner_{suffix}";
        var administrator = $"odc_t_madmin_{suffix}";
        var database = $"odc_t_m_{suffix}";
        var app = MasterDatabase.ApplicationRoleOf(database);
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        await using var setup = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString);
        await setup.OpenAsync(cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{account}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{OwnerPassword}'", cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{administrator}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AdministratorPassword}'", cancellationToken);
        var administration = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Username = administrator, Password = AdministratorPassword, Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString;
        await using var asAdministrator = new NpgsqlConnection(administration);
        await asAdministrator.OpenAsync(cancellationToken);
        var master = Master(account, OwnerPassword, database);
        var log = new RecordingLogger<OrganizationDatabaseAdmin>();

        try
        {
            var admin = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration), secrets, log);
            await using (var owner = master.OwnerContext(TimeSpan.FromMinutes(10)))
            {
                await owner.Database.MigrateAsync(cancellationToken);
            }

            // Before the role exists (a new server's first start) there is nothing to refuse.
            await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
            await PrepareAsync(admin, master, cancellationToken);

            await using var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString);
            await asOwner.OpenAsync(cancellationToken);
            await using var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.ApplicationConnectionString) { Pooling = false }.ConnectionString);
            await asApp.OpenAsync(cancellationToken);
            Assert.Equal("public", await ScalarAsync<string>(asOwner, "SHOW search_path", cancellationToken));
            await ExecuteAsync(asOwner, $"GRANT CREATE ON SCHEMA public TO \"{app}\"; GRANT CREATE ON DATABASE \"{database}\" TO \"{app}\"", cancellationToken);
            await ExecuteAsync(asApp, $"CREATE FUNCTION public.odc_probe() RETURNS int LANGUAGE sql AS 'SELECT 1'; CREATE SCHEMA \"{account}\"", cancellationToken);

            // The step before the migration takes the right back and refuses what was made with it; so do the grants after
            // it, and an operator's repair, which takes nothing away.
            var remedy = $"DROP ROUTINE IF EXISTS public.odc_probe(); DROP SCHEMA IF EXISTS {account};";
            var refusals = new[]
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken)),
                await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SecureMasterAsync(master, onlyAdd: true, cancellationToken)),
                await Assert.ThrowsAsync<InvalidOperationException>(() => admin.GrantMasterAsync(master, cancellationToken)),
                await Assert.ThrowsAsync<InvalidOperationException>(() => admin.GrantMasterAsync(master, onlyAdd: true, cancellationToken)),
            };
            Assert.All(refusals, refusal =>
            {
                Assert.Contains("function public.odc_probe()", refusal.Message, StringComparison.Ordinal);
                Assert.Contains($"schema {account}", refusal.Message, StringComparison.Ordinal);
                Assert.Contains(remedy, refusal.Message, StringComparison.Ordinal);
            });
            Assert.False(await ScalarAsync<bool>(asOwner, "SELECT has_schema_privilege(@a::name, 'public', 'CREATE') OR has_database_privilege(@a::name, current_database(), 'CREATE')", cancellationToken, app));

            await ExecuteAsync(asApp, remedy, cancellationToken);
            await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
            await PrepareAsync(admin, master, cancellationToken);

            // What the role makes without any right and nothing runs — a large object, a default privilege — stops
            // neither the start nor an operator's command (review R2-D02: one SELECT lo_create(0) of a session of the
            // role stopped them all); each step warns of it with the statements, which run nothing of the role's.
            const string Warned = "owns large objects or default privileges";
            await ExecuteAsync(asApp, "SELECT lo_create(0); ALTER DEFAULT PRIVILEGES GRANT SELECT ON TABLES TO PUBLIC", cancellationToken);
            var logged = log.Messages.Count;
            await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
            await admin.SecureMasterAsync(master, onlyAdd: true, cancellationToken);
            await admin.GrantMasterAsync(master, cancellationToken);
            await admin.GrantMasterAsync(master, onlyAdd: true, cancellationToken);
            var warnings = log.Messages.Skip(logged).Where(message => message.Contains(Warned, StringComparison.Ordinal)).ToList();
            Assert.Equal(4, warnings.Count);
            Assert.All(warnings, warning =>
            {
                Assert.Contains($"{app} {Warned} in the database {database} (2 in all", warning, StringComparison.Ordinal);
                Assert.Contains("SET search_path = pg_catalog; ", warning, StringComparison.Ordinal);
                Assert.Contains("SELECT pg_catalog.lo_unlink(", warning, StringComparison.Ordinal);
                Assert.EndsWith(" RESET search_path;", warning, StringComparison.Ordinal);
            });

            const string Before = "let a superuser run in that database: ";
            await ExecuteAsync(asApp, warnings[0][(warnings[0].IndexOf(Before, StringComparison.Ordinal) + Before.Length)..], cancellationToken);
            logged = log.Messages.Count;
            await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
            Assert.DoesNotContain(log.Messages.Skip(logged), message => message.Contains(Warned, StringComparison.Ordinal));

            // Another schema open to PUBLIC: the start refuses it, an operator's repair refuses no privilege.
            await ExecuteAsync(asOwner, "CREATE SCHEMA odc_extra; GRANT CREATE ON SCHEMA odc_extra TO PUBLIC", cancellationToken);
            await admin.SecureMasterAsync(master, onlyAdd: true, cancellationToken);
            var open = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken));
            Assert.Contains($"SET ROLE {account}; REVOKE CREATE ON SCHEMA odc_extra FROM PUBLIC; RESET ROLE;", open.Message, StringComparison.Ordinal);
            await ExecuteAsync(asOwner, "REVOKE CREATE ON SCHEMA odc_extra FROM PUBLIC", cancellationToken);
            await admin.SecureMasterAsync(master, onlyAdd: false, cancellationToken);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 300 }.ConnectionString))
            {
                await asOwner.OpenAsync(CancellationToken.None);
                await TestDatabases.DropAsync(asOwner, database, CancellationToken.None);
            }

            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{app}\"", CancellationToken.None);
            await asAdministrator.CloseAsync();
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{administrator}\"", CancellationToken.None);
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_operators_repair_grants_what_its_model_needs_and_leaves_a_newer_versions_tables_alone()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R2-Y04 = R5-Y02: an operator's command of an older build, run beside servers of a newer one, must not take
        // from the master's role a table its own model does not know. The start of the version that knows it stays strict.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var account = $"odc_t_mowner_{suffix}";
        var administrator = $"odc_t_madmin_{suffix}";
        var database = $"odc_t_m_{suffix}";
        var app = MasterDatabase.ApplicationRoleOf(database);
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        await using var setup = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString);
        await setup.OpenAsync(cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{account}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{OwnerPassword}'", cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{administrator}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AdministratorPassword}'", cancellationToken);
        var administration = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Username = administrator, Password = AdministratorPassword, Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString;
        await using var asAdministrator = new NpgsqlConnection(administration);
        await asAdministrator.OpenAsync(cancellationToken);
        var master = Master(account, OwnerPassword, database);

        try
        {
            var admin = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration), secrets);
            await using (var owner = master.OwnerContext(TimeSpan.FromMinutes(10)))
            {
                await owner.Database.MigrateAsync(cancellationToken);
            }

            await PrepareAsync(admin, master, cancellationToken);

            // A table a newer version added (its start granted it to the role) and the servers of that version use.
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString))
            {
                await asOwner.OpenAsync(cancellationToken);
                await ExecuteAsync(asOwner, "CREATE TABLE newer_feature (x int)", cancellationToken);
                await ExecuteAsync(asOwner, $"GRANT SELECT, INSERT ON newer_feature TO \"{app}\"", cancellationToken);

                // And what servers of the version before this one still do with a table this one only adds to (review
                // R5-Z05: a command of the new build, run before its migrate, took it from them), and a right this
                // version's model lacks altogether (a removed one is granted again).
                await ExecuteAsync(asOwner, $"GRANT UPDATE ON trust_list_approvals TO \"{app}\"", cancellationToken);
                await ExecuteAsync(asOwner, $"REVOKE SELECT ON trust_list_approvals FROM \"{app}\"", cancellationToken);
            }

            // Those servers were started with a larger pool than the command's settings say.
            await admin.EnsureMasterRoleAsync(master, 20, cancellationToken);

            // The operator's repair: the model's tables as the rule says, nothing taken from what the role has.
            await admin.EnsureMasterRoleAsync(master, 12, onlyAdd: true, cancellationToken);
            await admin.GrantMasterAsync(master, onlyAdd: true, cancellationToken);
            Assert.Equal(20, await ScalarAsync<int>(setup, "SELECT rolconnlimit FROM pg_roles WHERE rolname = @a", cancellationToken, app));
            await using (var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.ApplicationConnectionString) { Pooling = false }.ConnectionString))
            {
                await asApp.OpenAsync(cancellationToken);
                await ExecuteAsync(asApp, "INSERT INTO newer_feature (x) VALUES (1)", cancellationToken);
                Assert.Equal(1L, await ScalarAsync<long>(asApp, "SELECT count(*) FROM newer_feature", cancellationToken));
                await ExecuteAsync(asApp, "UPDATE users SET user_name = user_name WHERE false", cancellationToken);
                await ExecuteAsync(asApp, "UPDATE trust_list_approvals SET value = value WHERE false", cancellationToken);
                await AssertRefusedAsync(asApp, "UPDATE audit_entries SET details = 'x'", cancellationToken);
            }

            // The start of this version (which does not know the table) is strict: it takes the grants and the limit back.
            await PrepareAsync(admin, master, cancellationToken);
            Assert.Equal(12, await ScalarAsync<int>(setup, "SELECT rolconnlimit FROM pg_roles WHERE rolname = @a", cancellationToken, app));
            await using (var asApp = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.ApplicationConnectionString) { Pooling = false }.ConnectionString))
            {
                await asApp.OpenAsync(cancellationToken);
                await AssertRefusedAsync(asApp, "INSERT INTO newer_feature (x) VALUES (2)", cancellationToken);
                await AssertRefusedAsync(asApp, "UPDATE trust_list_approvals SET value = value WHERE false", cancellationToken);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 300 }.ConnectionString))
            {
                await asOwner.OpenAsync(CancellationToken.None);
                await TestDatabases.DropAsync(asOwner, database, CancellationToken.None);
            }

            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{app}\"", CancellationToken.None);
            await asAdministrator.CloseAsync();
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{administrator}\"", CancellationToken.None);
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_missing_master_is_created_by_the_administration_account_and_owned_by_the_masters_owner()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // Review R5-N07: a new server's first start creates the master; the owner of ConnectionStrings:Database has no
        // CREATEDB, so the administration account creates it for the owner.
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var account = $"odc_t_mowner_{suffix}";
        var stranger = $"odc_t_mother_{suffix}";
        var administrator = $"odc_t_madmin_{suffix}";
        var database = $"odc_t_m_{suffix}";
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        await using var setup = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString);
        await setup.OpenAsync(cancellationToken);
        await ExecuteAsync(setup, $"CREATE ROLE \"{administrator}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AdministratorPassword}'", cancellationToken);
        var administration = new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = "postgres", Username = administrator, Password = AdministratorPassword, Pooling = false, Timeout = 60, CommandTimeout = 300 }.ConnectionString;
        await using var asAdministrator = new NpgsqlConnection(administration);
        await asAdministrator.OpenAsync(cancellationToken);

        // The owner as production has it: no power, created by the administration account (which holds its admin option).
        await ExecuteAsync(asAdministrator, $"CREATE ROLE \"{account}\" LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '{OwnerPassword}'", cancellationToken);
        var master = Master(account, OwnerPassword, database);
        var admin = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), administration), secrets);

        try
        {
            Assert.True(await admin.EnsureMasterDatabaseAsync(master, cancellationToken));
            Assert.Equal(account, await ScalarAsync<string>(setup, "SELECT pg_get_userbyid(datdba)::text FROM pg_database WHERE datname = @a", cancellationToken, database));

            // Copied from template0 (review R2-A01) with the encoding and the locale a database gets on this server anyway.
            const string LikeTheServers = """
                SELECT (d.encoding, d.datcollate, d.datctype, d.datlocprovider) IS NOT DISTINCT FROM (t.encoding, t.datcollate, t.datctype, t.datlocprovider)
                FROM pg_database d, pg_database t WHERE d.datname = @a AND t.datname = 'template1'
                """;
            Assert.True(await ScalarAsync<bool>(setup, LikeTheServers, cancellationToken, database));

            // The membership it took for the statement is given back; a second start finds the database and does nothing.
            Assert.False(await ScalarAsync<bool>(asAdministrator, $"SELECT pg_has_role(current_user, '{account}', 'SET')", cancellationToken));
            Assert.False(await admin.EnsureMasterDatabaseAsync(master, cancellationToken));

            // An existing master is found by opening it: neither the database postgres nor the administration account is
            // needed (review R5-Z03: pg_hba.conf of a production server may let the owner into the master alone).
            var nobody = new NpgsqlConnectionStringBuilder(administration) { Username = $"odc_t_nobody_{suffix}", Password = "none" }.ConnectionString;
            var without = new OrganizationDatabaseAdmin(new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), nobody), secrets);
            Assert.False(await without.EnsureMasterDatabaseAsync(master, cancellationToken));

            // The owner migrates its own new database.
            await using (var owner = master.OwnerContext(TimeSpan.FromMinutes(10)))
            {
                await owner.Database.MigrateAsync(cancellationToken);
            }

            // An owner the administration account may not act for (it holds no admin option on it): refused, with the
            // statement a superuser runs instead, and nothing created.
            await ExecuteAsync(setup, $"CREATE ROLE \"{stranger}\" LOGIN NOSUPERUSER PASSWORD '{OwnerPassword}'", cancellationToken);
            var other = Master(stranger, OwnerPassword, database + "_x");
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.EnsureMasterDatabaseAsync(other, cancellationToken));
            Assert.Contains($"CREATE DATABASE \"{database}_x\" OWNER \"{stranger}\" TEMPLATE template0", refused.Message, StringComparison.Ordinal);
            Assert.False(await ScalarAsync<bool>(setup, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @a)", cancellationToken, database + "_x"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var asOwner = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 300 }.ConnectionString))
            {
                await asOwner.OpenAsync(CancellationToken.None);
                await TestDatabases.DropAsync(asOwner, database, CancellationToken.None);
            }

            await ExecuteAsync(asAdministrator, $"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
            await asAdministrator.CloseAsync();
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{stranger}\"", CancellationToken.None);
            await ExecuteAsync(setup, $"DROP ROLE IF EXISTS \"{administrator}\"", CancellationToken.None);
        }
    }

    /// <summary>
    /// The master's accounts with an owner of the test server.
    /// </summary>
    /// <param name="account">The owner's account.</param>
    /// <param name="password">Its password.</param>
    /// <param name="database">The master database.</param>
    /// <returns>The accounts.</returns>
    private static MasterDatabase Master(string account, string password, string database)
        => new(new NpgsqlConnectionStringBuilder(PostgresServer.Configured!) { Database = database, Username = account, Password = password, Timeout = 60, CommandTimeout = 300 }.ConnectionString, new DatabaseOptions { MaxPoolSize = 5 });

    /// <summary>
    /// What every start does after the master's migration: the role, then its privileges.
    /// </summary>
    /// <param name="admin">The administration of the databases.</param>
    /// <param name="master">The master's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task PrepareAsync(OrganizationDatabaseAdmin admin, MasterDatabase master, CancellationToken cancellationToken)
    {
        await admin.EnsureMasterRoleAsync(master, 12, cancellationToken);
        await admin.GrantMasterAsync(master, cancellationToken);
    }

    /// <summary>
    /// Whether a connection string signs in (a refused password or a missing CONNECT answers no).
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private static async Task<bool> CanConnectAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            return true;
        }
        catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification or PostgresErrorCodes.InsufficientPrivilege)
        {
            return false;
        }
    }

    /// <summary>
    /// Asserts that a statement is refused for want of a privilege.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task AssertRefusedAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql, cancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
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
    /// <param name="parameter">The value of <c>@a</c>, if any.</param>
    /// <returns>The value.</returns>
    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken cancellationToken, string? parameter = null)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        if (parameter is not null)
        {
            command.Parameters.AddWithValue("a", parameter);
        }

        return (T)Convert.ChangeType((await command.ExecuteScalarAsync(cancellationToken))!, typeof(T), CultureInfo.InvariantCulture);
    }
}
