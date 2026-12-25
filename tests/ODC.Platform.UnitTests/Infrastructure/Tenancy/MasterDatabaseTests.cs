using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The master database's two accounts without PostgreSQL (review R5-Q05): the application role's derived password, the
/// connection strings of the owner and of the application, when the requests stay with the owner, the role's connection
/// limit, the refusals checked before any connection, and the connections the log's pool adds to the budget (the role on
/// a real server: <c>MasterRoleTests</c>; the host connecting as it: <c>OrganizationLifecycleTests</c> of the
/// integration tests).
/// </summary>
public sealed class MasterDatabaseTests
{
    /// <summary>
    /// The owner's connection string of the tests (nothing opens it).
    /// </summary>
    private const string Owner = "Host=db.invalid;Port=5433;Database=odc;Username=odc;Password=owner-secret";

    [Fact]
    public void The_application_password_is_derived_from_the_owners_and_the_database()
    {
        var password = MasterDatabase.ApplicationPasswordOf("owner-secret", "odc");

        // The same inputs give the same password on every server; another database or owner's password another one.
        Assert.Equal(password, MasterDatabase.ApplicationPasswordOf("owner-secret", "odc"));
        Assert.NotEqual(password, MasterDatabase.ApplicationPasswordOf("owner-secret", "odc_other"));
        Assert.NotEqual(password, MasterDatabase.ApplicationPasswordOf("owner-secret-2", "odc"));

        // 256 bits in base64url without padding.
        Assert.Equal(43, password.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", password);

        // HMAC-SHA256 keyed with the owner's password over the purpose and the database, as documented.
        var expected = System.Security.Cryptography.HMACSHA256.HashData("owner-secret"u8.ToArray(), "ODC master application role\nodc"u8.ToArray());
        Assert.Equal(System.Buffers.Text.Base64Url.EncodeToString(expected), password);
        Assert.Throws<ArgumentException>(() => MasterDatabase.ApplicationPasswordOf(string.Empty, "odc"));
    }

    [Fact]
    public void The_requests_connect_as_the_application_role_and_the_owner_keeps_its_string()
    {
        var master = new MasterDatabase(Owner, new DatabaseOptions { MaxPoolSize = 40 });

        Assert.True(master.SeparateRole);
        Assert.Null(master.SharedReason);
        Assert.Equal(("odc", "odc_app", "odc"), (master.DatabaseName, master.ApplicationRole, master.OwnerName));

        var application = new NpgsqlConnectionStringBuilder(master.ApplicationConnectionString);
        Assert.Equal(("odc_app", MasterDatabase.ApplicationPasswordOf("owner-secret", "odc"), "odc", "db.invalid", 5433, 40), (application.Username, application.Password, application.Database, application.Host, application.Port, application.MaxPoolSize));

        // The owner's string is the configured one with the master's pool limit (the organizations' strings derive from it).
        var owner = new NpgsqlConnectionStringBuilder(master.OwnerConnectionString);
        Assert.Equal(("odc", "owner-secret", 40), (owner.Username, owner.Password, owner.MaxPoolSize));
        Assert.Equal(DatabaseOptions.Pooled(Owner, 40), master.OwnerConnectionString);
    }

    [Fact]
    public void Every_connection_of_the_cabinet_looks_bare_names_up_in_its_own_schema_alone()
    {
        // Review R2-B01: the server's default begins with a schema named like the role ("$user"). A path the operator's
        // connection string names does not win either.
        const string Configured = Owner + ";Search Path=odc,public";
        var master = new MasterDatabase(Configured, new DatabaseOptions());
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var id = Guid.NewGuid();
        var organization = new Organization(id, "ORG", "Organization", "odc_org_org");
        organization.BeginCreation(secrets.ProtectPassword(id, "owner"), secrets.ProtectPassword(id, "app"), secrets.ProtectFileKey(OrganizationSecrets.OwnerOf(id), new byte[32]));
        var databases = new OrganizationDatabases(master.OwnerConnectionString, secrets, Options.Create(new OrganizationOptions()), "Host=db.invalid;Database=postgres;Username=odc_admin;Password=x;Search Path=odc_admin");
        var fallback = new OrganizationDatabases(Configured, secrets, Options.Create(new OrganizationOptions()));

        string[] connectionStrings =
        [
            master.OwnerConnectionString, master.ApplicationConnectionString, databases.ConnectionStringOf(organization), databases.OwnerConnectionStringOf(organization),
            databases.AdministrationConnectionString(), fallback.AdministrationConnectionString("odc_org_org"), fallback.OwnerConnectionStringOf(organization), DatabaseOptions.Pooled(Owner, 2, DatabaseOptions.LogSuffix),
        ];
        Assert.All(connectionStrings, static connectionString => Assert.Equal("public", new NpgsqlConnectionStringBuilder(connectionString).SearchPath));
        Assert.Equal("pg_catalog", new NpgsqlConnectionStringBuilder(MasterLocks.SessionOf(Configured)).SearchPath);

        // A log database of its own is not the cabinet's: its table may stand in a schema the operator chose.
        Assert.Equal("logs", new NpgsqlConnectionStringBuilder(DatabaseOptions.Pooled("Host=logs.invalid;Database=logs;Search Path=logs", 2, keepSearchPath: true)).SearchPath);
    }

    [Fact]
    public void Without_a_password_or_with_the_setting_off_the_requests_stay_with_the_owner()
    {
        var off = new MasterDatabase(Owner, new DatabaseOptions { SeparateRole = false });
        var integrated = new MasterDatabase("Host=db.invalid;Database=odc;Username=odc", new DatabaseOptions());
        var nameless = new MasterDatabase("Host=db.invalid;Username=odc;Password=owner-secret", new DatabaseOptions());

        foreach (var master in new[] { off, integrated, nameless })
        {
            Assert.False(master.SeparateRole);
            Assert.NotNull(master.SharedReason);
            Assert.Equal(master.OwnerConnectionString, master.ApplicationConnectionString);
            Assert.Null(master.ApplicationPassword);
        }

        Assert.Contains("SeparateRole", off.SharedReason, StringComparison.Ordinal);
        Assert.Contains("no password", integrated.SharedReason, StringComparison.Ordinal);
    }

    [Fact]
    public void The_setting_binds_and_is_on_by_default()
    {
        Assert.True(new DatabaseOptions().SeparateRole);
        Assert.True(DatabaseOptions.Read(Configuration([])).SeparateRole);
        Assert.False(DatabaseOptions.Read(Configuration(new() { ["Database:SeparateRole"] = "false" })).SeparateRole);
        Assert.True(DatabaseOptions.Read(Configuration(new() { ["Database:SeparateRole"] = "nonsense" })).SeparateRole);

        var master = MasterDatabase.Of(Configuration(new() { ["ConnectionStrings:Database"] = Owner, ["Database:SeparateRole"] = "false" }));
        Assert.False(master.SeparateRole);
        Assert.Throws<InvalidOperationException>(() => MasterDatabase.Of(Configuration([])));
    }

    [Fact]
    public void The_roles_connection_limit_admits_the_pools_of_every_server_and_an_operator_command_and_every_lock()
    {
        // The pool on every server and on one operator command, four lifecycle locks per server (the background round, a
        // deletion a request finishes, another request and its lock of the suspensions), the operator command's lifecycle
        // lock, a start's lifecycle lock per organization prepared at once and two more (reviews R5-V09, R5-Y05).
        Assert.Equal(4, DatabaseOptions.LockConnectionsPerServer);
        Assert.Equal((30 * 2) + 4 + 1 + 4 + 2, new DatabaseOptions().ApplicationConnectionLimit(1, 4));
        Assert.Equal((40 * 4) + (4 * 3) + 1 + 8 + 2, new DatabaseOptions { MaxPoolSize = 40 }.ApplicationConnectionLimit(3, 8));
        Assert.Equal(
            "CREATE ROLE \"odc_app\" WITH LOGIN CONNECTION LIMIT 71 PASSWORD 'SCRAM-SHA-256$4096:verifier'",
            OrganizationDatabaseAdmin.RoleStatement("odc_app", exists: false, login: true, new DatabaseOptions().ApplicationConnectionLimit(1, 4), "SCRAM-SHA-256$4096:verifier"));
    }

    [Theory]
    [InlineData(150012, false)]
    [InlineData(180007, false)]
    [InlineData(189999, false)]
    [InlineData(190000, true)]
    [InlineData(200001, true)]
    public void A_server_older_than_postgresql_19_stops_the_start_and_the_commands(int version, bool served)
    {
        // Review R5-N10: nothing tests the cabinet on an older release; refused in every environment.
        var refusal = ODC.Platform.Infrastructure.Persistence.Seeding.DatabaseInitializer.ServerVersionRefusal(version);

        Assert.Equal(served, refusal is null);
        if (!served)
        {
            Assert.Contains("PostgreSQL 19 or newer", refusal, StringComparison.Ordinal);
            Assert.Contains($"server_version_num {version}", refusal, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("13.22", 130022)]
    [InlineData("18.7 (Debian 18.7-1.pgdg12+1)", 180007)]
    public async Task An_old_server_is_refused_before_anything_is_asked_of_it(string version, int number)
    {
        // Review R5-A01: every start and command takes a lock first, and its session sets idle_session_timeout, which
        // PostgreSQL 13 does not know: 42704 instead of the refusal of the version.
        await using var server = new OldPostgresServer(version);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => MasterLocks.TakeAsync(server.ConnectionString, MasterLocks.Start, TimeSpan.Zero, TestContext.Current.CancellationToken));

        Assert.Contains("PostgreSQL 19 or newer", refused.Message, StringComparison.Ordinal);
        Assert.Contains($"server_version_num {number}", refused.Message, StringComparison.Ordinal);
        Assert.Empty(server.Asked);
    }

    [Fact]
    public void A_database_of_the_cabinet_is_never_a_copy_of_template1()
    {
        // Review R2-A01: template1 of a server brought from PostgreSQL 14 or older still lets PUBLIC create in public.
        Assert.Equal("CREATE DATABASE \"odc_org_a\" OWNER \"odc_org_a_owner\" TEMPLATE template0", OrganizationDatabaseAdmin.DatabaseStatement("odc_org_a", "odc_org_a_owner", string.Empty));
        Assert.Equal("CREATE DATABASE \"odc_org_a\" TEMPLATE template0 ENCODING 'UTF8'", OrganizationDatabaseAdmin.DatabaseStatement("odc_org_a", null, " ENCODING 'UTF8'"));
    }

    [Fact]
    public void The_application_role_writes_only_the_models_tables_and_only_adds_to_the_trail_and_the_keys()
    {
        MasterTables model;
        using (var context = new MasterDatabase(Owner, new DatabaseOptions()).OwnerContext(TimeSpan.FromSeconds(30)))
        {
            model = MasterTables.Of(context.Model);
        }

        // Exactly these, whatever the entities are called: one missing here would let the requests change evidence or keys.
        Assert.Equal(
            ["audit_checkpoints", "audit_entries", "audit_links", "audit_links_quarantine", "data_protection_keys", "platform_secrets", "tax_number_confirmations", "trust_list_approvals"],
            model.AppendOnly.Order(StringComparer.Ordinal));
        Assert.Subset(model.All.ToHashSet(StringComparer.Ordinal), model.AppendOnly.ToHashSet(StringComparer.Ordinal));

        Assert.Equal(MasterTableAccess.ReadAndWrite, OrganizationDatabaseAdmin.MasterAccessOf("users", model));

        // Audit DB-01: the registry's names, passwords, keys and decisions to delete are the owner's.
        Assert.Equal(MasterTableAccess.Registry, OrganizationDatabaseAdmin.MasterAccessOf("organizations", model));

        // Reviews R5-Q05 and R2-X02: the trail, the key ring and the platform's secrets are only read and added to.
        Assert.Equal(MasterTableAccess.ReadAndAdd, OrganizationDatabaseAdmin.MasterAccessOf("audit_entries", model));
        Assert.Equal(MasterTableAccess.ReadAndAdd, OrganizationDatabaseAdmin.MasterAccessOf("data_protection_keys", model));
        Assert.Equal(MasterTableAccess.ReadAndAdd, OrganizationDatabaseAdmin.MasterAccessOf("platform_secrets", model));

        // Review R2-Y05: so are the evidence of bound taxpayer numbers and the approvals of trust lists.
        Assert.Equal(MasterTableAccess.ReadAndAdd, OrganizationDatabaseAdmin.MasterAccessOf("tax_number_confirmations", model));
        Assert.Equal(MasterTableAccess.ReadAndAdd, OrganizationDatabaseAdmin.MasterAccessOf("trust_list_approvals", model));

        // The migrations' history is only read.
        Assert.Equal(MasterTableAccess.Read, OrganizationDatabaseAdmin.MasterAccessOf("__EFMigrationsHistory", model));

        // Review R2-X01: the log and any other table outside the model are the owner's alone.
        Assert.Equal(MasterTableAccess.None, OrganizationDatabaseAdmin.MasterAccessOf("logs", model));
        Assert.Equal(MasterTableAccess.None, OrganizationDatabaseAdmin.MasterAccessOf("Users", model));
    }

    [Fact]
    public async Task A_name_postgres_would_cut_and_an_owner_named_like_the_role_are_refused_before_any_connection()
    {
        var admin = Admin();
        var longName = new string('m', 60);
        var tooLong = new MasterDatabase($"Host=db.invalid;Database={longName};Username=odc;Password=owner-secret", new DatabaseOptions());
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.EnsureMasterRoleAsync(tooLong, 32, TestContext.Current.CancellationToken));
        Assert.Contains("63 bytes", refused.Message, StringComparison.Ordinal);

        var sameName = new MasterDatabase("Host=db.invalid;Database=odc;Username=odc_app;Password=owner-secret", new DatabaseOptions());
        refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.EnsureMasterRoleAsync(sameName, 32, TestContext.Current.CancellationToken));
        Assert.Contains("must be another account", refused.Message, StringComparison.Ordinal);

        // Without a role of its own nothing is done (and nothing is opened).
        var shared = new MasterDatabase(Owner, new DatabaseOptions { SeparateRole = false });
        await admin.EnsureMasterRoleAsync(shared, 32, TestContext.Current.CancellationToken);
        await admin.GrantMasterAsync(shared, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_logs_pool_counts_whenever_the_log_is_on_the_masters_server()
    {
        var organizations = new OrganizationOptions { MaxPoolSize = 10, Servers = 1, MigrationParallelism = 4 };
        var pools = new DatabaseOptions { MaxPoolSize = 30, LogsMaxPoolSize = 2 };

        // In the master (its owner's own pool now), in a database of its own on the same server, or elsewhere.
        Assert.True(DatabaseOptions.LogsOnTheMasterServer(Owner, null));
        Assert.True(DatabaseOptions.LogsOnTheMasterServer(Owner, "Host=DB.invalid;Port=5433;Database=odc_logs;Username=logs;Password=x"));
        Assert.False(DatabaseOptions.LogsOnTheMasterServer(Owner, "Host=logs.invalid;Port=5433;Database=odc_logs"));
        Assert.False(DatabaseOptions.LogsOnTheMasterServer(Owner, "Host=db.invalid;Port=5432;Database=odc_logs"));

        Assert.Equal(30 + 2 + 10, pools.ConnectionsOfOneServer(1, organizations, logsOnThisServer: DatabaseOptions.LogsOnTheMasterServer(Owner, null)));
        Assert.Equal(30 + 10, pools.ConnectionsOfOneServer(1, organizations, logsOnThisServer: false));
    }

    [Fact]
    public void A_log_without_a_table_takes_no_connections()
    {
        Assert.True(DatabaseOptions.LogTableOnTheMasterServer(Owner, Configuration([])));
        Assert.True(DatabaseOptions.LogTableOnTheMasterServer(Owner, Configuration(new() { ["Logs:DatabaseTable"] = "logs" })));
        Assert.False(DatabaseOptions.LogTableOnTheMasterServer(Owner, Configuration(new() { ["Logs:DatabaseTable"] = string.Empty })));
    }

    /// <summary>
    /// A configuration of the given values.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The configuration.</returns>
    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    /// <summary>
    /// The administration of databases on a server nothing reaches.
    /// </summary>
    /// <returns>The administration.</returns>
    private static OrganizationDatabaseAdmin Admin()
    {
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        return new OrganizationDatabaseAdmin(new OrganizationDatabases(Owner, secrets, Options.Create(new OrganizationOptions())), secrets);
    }
}
