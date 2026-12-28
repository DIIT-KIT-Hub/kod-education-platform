using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the administration of the databases builds contexts on the owner's connection (migrations, backups, checks)

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Creates, migrates, locks, restores and drops the database of an organization and its PostgreSQL roles with the
/// administration account (<see cref="OrganizationDatabases.AdministrationConnectionString"/>: it needs <c>CREATEDB</c>
/// and <c>CREATEROLE</c>, never <c>SUPERUSER</c>). The repair at every start can run again without harm, but it never
/// creates a missing database of an organization again (that would hide lost data behind an empty database), and a new
/// organization never takes over a database or roles that exist already. The master database's application role
/// (<see cref="MasterDatabase"/>, review R5-Q05) is created and repaired here the same way
/// (<see cref="EnsureMasterRoleAsync(MasterDatabase, int, CancellationToken)"/>, <see cref="GrantMasterAsync(MasterDatabase, CancellationToken)"/>).
/// </summary>
/// <remarks>
/// The owner role (<c>&lt;database&gt;_owner</c>) owns the database and runs the migrations; the application role
/// (<c>&lt;database&gt;_app</c>) reads and writes the data of the tables the owner creates (default privileges), without
/// DDL — no <c>CREATE</c> on the schema or the database, checked after the grants and after every migration (reviews R2-A01,
/// R2-A02), nor anything it owns from before (review R2-B01) —, only reads and adds entries of the audit trail and only reads the migrations' history (review R5-07). Nobody else may connect: <c>CONNECT</c> is revoked from
/// <c>PUBLIC</c>. Both roles get only <c>LOGIN</c>, a connection limit and a password; an existing role with more
/// (superuser, creating databases or roles, replication, bypassing row security) is refused, not changed — a
/// non-superuser cannot change those attributes and must not keep such a role.
/// </remarks>
/// <param name="databases">Where the databases are.</param>
/// <param name="secrets">Decrypts the passwords.</param>
/// <param name="logger">The logger (null: nothing is logged).</param>
public sealed partial class OrganizationDatabaseAdmin(OrganizationDatabases databases, OrganizationSecrets secrets, ILogger<OrganizationDatabaseAdmin>? logger = null)
{
    /// <summary>
    /// The suffix of the database a backup is restored into before it replaces the organization's one (the names stay
    /// within the 63 characters of PostgreSQL: <see cref="Organization.DatabaseNameMaxLength"/> + 4). The <c>$</c> is in no
    /// name <see cref="OrganizationDatabases.NameFor"/> makes, so no organization's own database has such a name, whatever
    /// its code (review TEN-N1: with <c>_rst</c> and <c>_old</c> the database of FUND-OLD was the one a restore or the
    /// deletion of FUND dropped).
    /// </summary>
    public const string RestoreSuffix = "$rst";

    /// <summary>
    /// The suffix of the replaced database while a restored one takes its name (no organization's own name either:
    /// <see cref="RestoreSuffix"/>).
    /// </summary>
    public const string PreviousSuffix = "$old";

    /// <summary>
    /// The registry of organizations in the master (<see cref="MasterTableAccess.Registry"/>).
    /// </summary>
    public const string RegistryTable = "organizations";

    /// <summary>
    /// The backstops of a role that serves the requests (the master's application role and every organization's), set on
    /// the role so every session of it starts with them (review of the database design): a statement runs at most two
    /// minutes, and a transaction left open between two statements — a process that froze, an await that never ended —
    /// is ended after a minute instead of holding its locks and the vacuum's horizon for ever. The owners (migrations,
    /// backups) and the sessions of the locks (<see cref="MasterLocks"/>, which turn them off) are not limited. The
    /// schemas a bare name is looked up in are pinned here too, for a session that is not the cabinet's
    /// (<see cref="DatabaseOptions.SearchPath"/>, review R2-B01).
    /// </summary>
    public static readonly IReadOnlyList<(string Setting, string Value)> ApplicationRoleSettings =
    [
        ("statement_timeout", "2min"),
        ("idle_in_transaction_session_timeout", "1min"),
        ("search_path", DatabaseOptions.SearchPath),
    ];

    /// <summary>
    /// The settings of an organization's owner role (review R2-B01): only the schemas of a bare name, so a schema named
    /// like the role never comes first in an operator's session either. The master's owner is the operator's own account,
    /// whose settings the cabinet does not touch: its connections pin the schemas themselves.
    /// </summary>
    public static readonly IReadOnlyList<(string Setting, string Value)> OwnerRoleSettings = [("search_path", DatabaseOptions.SearchPath)];

    /// <summary>
    /// The columns of the registry the master's application role may change (audit DB-01): the names, the state and what the
    /// background work records of a creation, a migration or a failed deletion. Every other one — the database's name, the
    /// passwords of its roles, the key of its files, the sealed decision to delete it and its moment — is written by the
    /// master's owner (<see cref="MasterDatabase.SaveAsOwnerAsync"/>), a new column too until it is named here.
    /// </summary>
    public static readonly IReadOnlyList<string> RegistryWritableColumns =
        ["code", "name", "short_name", "state", "schema_version", "migrated_at", "creation_step", "deletion_error", "deletion_failed_at", "updated_at"];

    /// <summary>
    /// The most connections of the owner role (migrations and backups).
    /// </summary>
    private const int OwnerConnectionLimit = 4;

    /// <summary>
    /// The longest name of a role (PostgreSQL cuts a longer identifier to 63 bytes).
    /// </summary>
    private const int MaxRoleNameBytes = 63;

    /// <summary>
    /// The privileges an organization's role must not hold (columns of <c>pg_roles</c>).
    /// </summary>
    private const string ForbiddenAttributes = "rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls";

    /// <summary>
    /// Ends the sessions of the databases <c>@databases</c> that the administration account may end: those of roles whose
    /// privileges it has (the organization's, and its own), never its own session; the server's background workers
    /// (no role) and other roles' sessions are left alone — a non-superuser's attempt would fail with 42501.
    /// </summary>
    private const string EndSessions =
        "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = ANY(@databases) AND pid <> pg_backend_pid() AND usesysid IS NOT NULL AND pg_has_role(usesysid, 'USAGE')";

    /// <summary>
    /// The table of the migrations' history (EF Core's), in the master and in every organization's database.
    /// </summary>
    private const string MigrationsHistory = "__EFMigrationsHistory";

    /// <summary>
    /// The tables of an organization's database its application role only reads and adds: the audit trail and its chain
    /// (the links, those set aside and the sealed checkpoints, <c>AuditChain</c>).
    /// </summary>
    private static readonly string[] AppendOnlyTables = ["audit_entries", "audit_links", "audit_checkpoints", "audit_links_quarantine"];

    /// <summary>
    /// The latest migration of an organization's database (the schema every organization must have to answer requests).
    /// </summary>
    /// <returns>The migration identifier.</returns>
    public static string LatestMigration()
    {
        using var db = Unconnected();
        return db.Database.GetMigrations().Last();
    }

    /// <summary>
    /// The statement that creates or changes an organization's role: only <c>LOGIN</c> (or <c>NOLOGIN</c>), the
    /// connection limit and, when given, the password verifier — the attributes a non-superuser with <c>CREATEROLE</c>
    /// may set.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="exists">Whether the role exists (ALTER) or not (CREATE).</param>
    /// <param name="login">Whether the role may sign in.</param>
    /// <param name="connectionLimit">The most connections.</param>
    /// <param name="passwordVerifier">The SCRAM-SHA-256 verifier of a new password (null: keep the password).</param>
    /// <returns>The statement.</returns>
    public static string RoleStatement(string role, bool exists, bool login, int connectionLimit, string? passwordVerifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(role);
        var attributes = $"{(login ? "LOGIN" : "NOLOGIN")} CONNECTION LIMIT {connectionLimit}";
        if (passwordVerifier is not null)
        {
            attributes += $" PASSWORD {Literal(passwordVerifier)}";
        }

        return $"{(exists ? "ALTER" : "CREATE")} ROLE {Quote(role)} WITH {attributes}";
    }

    /// <summary>
    /// The statement that creates a database of the cabinet: copied from <c>template0</c>, which nobody changes (review
    /// R2-A01). <c>template1</c> of a server brought from PostgreSQL 14 or older still has a schema <c>public</c> of the
    /// superuser's with <c>CREATE</c> for <c>PUBLIC</c>, and any server's may hold objects somebody added there.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="owner">Its owner (null: the account that runs the statement).</param>
    /// <param name="locale">The encoding and locale clauses (<see cref="ReadLocaleAsync"/>; empty: those of
    /// <c>template0</c>).</param>
    /// <returns>The statement.</returns>
    public static string DatabaseStatement(string database, string? owner, string locale)
    {
        ArgumentException.ThrowIfNullOrEmpty(database);
        ArgumentNullException.ThrowIfNull(locale);
        return $"CREATE DATABASE {Quote(database)}{(owner is null ? string.Empty : $" OWNER {Quote(owner)}")} TEMPLATE template0{locale}";
    }

    /// <summary>
    /// What the master database's application role may do with a table of the master: the tables of the master's model
    /// read and write, but for the platform's audit trail with its chain, the Data Protection key ring, the platform's
    /// secrets and what a module declares as only added (<see cref="Modules.ModuleData.AppendOnly"/>: the evidence of bound
    /// taxpayer numbers, the approvals of trust lists), which it only reads and adds to (reviews R5-Q05,
    /// R2-X02, R2-Y05: a changed or removed key would forge a session key or destroy the key ring, changed evidence would
    /// bind a number to another account, a changed approval would trust another authority; nothing of the cabinet updates
    /// or deletes any of them), the registry of organizations, of which it changes only
    /// <see cref="RegistryWritableColumns"/> and removes nothing (audit DB-01), and the migrations' history, which it only reads; any other table — the log (review
    /// R2-X01), whatever an operator created — is the owner's alone.
    /// </summary>
    /// <param name="table">The table's name (in the schema <c>public</c>).</param>
    /// <param name="model">The tables of the master's model.</param>
    /// <returns>The access.</returns>
    public static MasterTableAccess MasterAccessOf(string table, MasterTables model)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(model);
        if (table == MigrationsHistory)
        {
            return MasterTableAccess.Read;
        }

        if (!model.All.Contains(table))
        {
            return MasterTableAccess.None;
        }

        if (table == RegistryTable)
        {
            return MasterTableAccess.Registry;
        }

        return model.AppendOnly.Contains(table) ? MasterTableAccess.ReadAndAdd : MasterTableAccess.ReadAndWrite;
    }

    /// <summary>
    /// The version of the PostgreSQL server, also of one that lost the master database (the platform's restore asks before
    /// it creates the database again).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version it tells as a session begins.</returns>
    public async Task<Version> ReadServerVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(null, cancellationToken);
            return connection.PostgreSqlVersion;
        }
        catch (PostgresException missing) when (missing.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            await using var connection = await OpenAsync("postgres", cancellationToken);
            return connection.PostgreSqlVersion;
        }
    }

    /// <summary>
    /// Whether the organization's database exists on the server.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public async Task<bool> DatabaseExistsAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        return await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", organization.DatabaseName));
    }

    /// <summary>
    /// Whether the organization's database or one of its roles exists on the server (a new organization must not take
    /// them over).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<bool> ExistsAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        await using var connection = await OpenAsync(null, cancellationToken);
        return await ExecuteScalarAsync<bool>(
            connection,
            "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @database) OR EXISTS (SELECT 1 FROM pg_roles WHERE rolname IN (@owner, @app))",
            cancellationToken,
            ("database", database),
            ("owner", OrganizationDatabases.OwnerRole(database)),
            ("app", OrganizationDatabases.AppRole(database)));
    }

    /// <summary>
    /// Creates the roles, the database and its privileges of an organization being created, whatever of it is missing
    /// (an interrupted creation goes on where it stopped).
    /// </summary>
    /// <param name="organization">The organization (state <see cref="OrganizationState.Creating"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task CreateAsync(Organization organization, CancellationToken cancellationToken)
        => PrepareAsync(organization, createDatabase: true, cancellationToken);

    /// <summary>
    /// Repairs the roles (attributes, connection limit, a password that no longer signs in, the administration account's
    /// membership) and the privileges of an existing organization's database. A missing database is not created again:
    /// it fails, and the organization stays unavailable until the operator restores it.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task RepairAsync(Organization organization, CancellationToken cancellationToken)
        => PrepareAsync(organization, createDatabase: false, cancellationToken);

    /// <summary>
    /// Creates or repairs the roles alone, before a restore of an organization whose database is gone: a server restored
    /// from the backups has neither (audit finding DB-06).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RepairRolesAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        await EnsureRolesAsync(connection, organization, cancellationToken);
    }

    /// <summary>
    /// Brings the organization's database to the latest migration as its owner and keeps its audit trail append-only for
    /// the application role.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last applied migration.</returns>
    public Task<string> MigrateAsync(Organization organization, CancellationToken cancellationToken)
        => MigrateAsync(organization, null, cancellationToken);

    /// <summary>
    /// Gathers the planner's statistics of a database of the organization as its owner: a dump carries none of what
    /// <c>ANALYZE</c> found, so until autovacuum comes round the plans of a restored database are guesses.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every table is analyzed.</returns>
    public async Task AnalyzeAsync(Organization organization, string database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var db = OwnerContext(organization, database);
        await db.Database.ExecuteSqlRawAsync("ANALYZE", cancellationToken);
    }

    /// <summary>
    /// Brings a database of the organization (its own or the one a backup is restored into) to the latest migration as
    /// its owner and keeps its audit trail append-only for the application role. A database where the application role
    /// owns anything that could run is refused before the owner runs a statement there
    /// (<see cref="ApplicationRoleObjects.RefuseAsync"/>, review R2-B01; a large object or a default privilege of the
    /// role is a warning: review R2-D02).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database (null: the organization's own).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last applied migration.</returns>
    public async Task<string> MigrateAsync(Organization organization, string? database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (databases.HasRoles(organization))
        {
            var inside = new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)) { Database = database ?? organization.DatabaseName };
            await ApplicationRoleObjects.RefuseAsync(inside.ConnectionString, OrganizationDatabases.AppRole(organization.DatabaseName), OrganizationDatabases.OwnerRole(organization.DatabaseName), ownedOnly: false, logger ?? NullLogger<OrganizationDatabaseAdmin>.Instance, cancellationToken);
        }

        await using var db = OwnerContext(organization, database);
        await KnownMigrations.EnsureAsync(db.Database, database ?? organization.DatabaseName, cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        if (databases.HasRoles(organization))
        {
            // Again after the migration: a table it created (the history of a new database, a trail a migration rebuilt)
            // got the default privileges. The application role reads and adds audit entries and reads the history.
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await db.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await RestrictOrganizationAppAsync(connection, organization, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }

        return (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Last();
    }

    /// <summary>
    /// Lets the application role connect again (after a suspension).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task UnlockAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!databases.HasRoles(organization))
        {
            return;
        }

        await using var connection = await OpenAsync(null, cancellationToken);
        await ExecuteAsync(connection, $"ALTER ROLE {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))} LOGIN", cancellationToken);
    }

    /// <summary>
    /// Stops the application role from connecting and ends its connections (a suspension). The administration account is
    /// a member of the role, so it may end them without being a superuser. This process's pools of the organization are
    /// emptied, and only they (<see cref="OrganizationDatabases.ClearPoolsOf"/>, review R5-10): the master's, the log's
    /// and the other organizations' connections stay open.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task LockAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!databases.HasRoles(organization))
        {
            return;
        }

        var app = OrganizationDatabases.AppRole(organization.DatabaseName);
        await using var connection = await OpenAsync(null, cancellationToken);
        await ExecuteAsync(connection, $"ALTER ROLE {Quote(app)} NOLOGIN", cancellationToken);
        await ExecuteAsync(connection, "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE usename = @role", cancellationToken, ("role", app));
        databases.ClearPoolsOf(organization);
    }

    /// <summary>
    /// Sets new passwords of the roles.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="ownerPassword">The owner's password.</param>
    /// <param name="appPassword">The application role's password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ChangePasswordsAsync(Organization organization, string ownerPassword, string appPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        await ExecuteAsync(connection, $"ALTER ROLE {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))} PASSWORD {Literal(ScramVerifier.Of(ownerPassword))}", cancellationToken);
        await ExecuteAsync(connection, $"ALTER ROLE {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))} PASSWORD {Literal(ScramVerifier.Of(appPassword))}", cancellationToken);
    }

    /// <summary>
    /// Whether the server accepts these passwords of both roles (an interrupted rotation: were the new ones set?). Only a
    /// refused password answers no (review R4-X07): a server that is down, starting or out of connections says nothing
    /// about it, and forgetting new passwords the roles already have on such an answer would lose them.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="ownerPassword">The owner's password.</param>
    /// <param name="appPassword">The application role's password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="NpgsqlException">When the server did not answer whether a password is right.</exception>
    /// <exception cref="InvalidOperationException">When the server refused the sign-in without saying it.</exception>
    public async Task<bool> SignInWithAsync(Organization organization, string ownerPassword, string appPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        return await IsPasswordOfAsync(OrganizationDatabases.OwnerRole(database), ownerPassword, database, cancellationToken)
            && (!organization.IsActive || await IsPasswordOfAsync(OrganizationDatabases.AppRole(database), appPassword, database, cancellationToken));
    }

    /// <summary>
    /// Creates the empty database a backup is restored into (dropping one left by an interrupted restore), owned and
    /// privileged like the organization's own.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name of the new database.</returns>
    public async Task<string> CreateRestoreDatabaseAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var scratch = organization.DatabaseName + RestoreSuffix;
        await using (var connection = await OpenAsync(null, cancellationToken))
        {
            await DropDatabaseAsync(connection, organization, scratch, cancellationToken);
            await CreateDatabaseAsync(connection, organization, scratch, cancellationToken);
        }

        if (databases.HasRoles(organization))
        {
            await GrantAsync(organization, scratch, cancellationToken);
        }

        return scratch;
    }

    /// <summary>
    /// Puts a restored database in place of the organization's one: the old one is renamed aside, the restored one takes
    /// its name (on a failure the old one gets its name back) and only then is the old one dropped. A replacement that
    /// was cut off between the two renames (the process ended) left the old one aside under its name: it gets the
    /// organization's name back first, so a second restore never drops the only copy of the data (review R5-N08).
    /// </summary>
    /// <param name="organization">The organization (suspended: nobody works in it).</param>
    /// <param name="restored">The restored database (the one of <see cref="CreateRestoreDatabaseAsync"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">One of the names belongs to another organization: nothing was renamed or
    /// dropped.</exception>
    public async Task ReplaceDatabaseAsync(Organization organization, string restored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        var previous = database + PreviousSuffix;
        if (restored != database + RestoreSuffix)
        {
            throw new ArgumentException("Only the database of a restore takes the organization's name.", nameof(restored));
        }

        await EnsureNobodyElsesAsync(organization, [database, restored, previous], cancellationToken);
        databases.ClearPoolsOf(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        const string Exists = "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)";
        if (!await ExecuteScalarAsync<bool>(connection, Exists, cancellationToken, ("name", database))
            && await ExecuteScalarAsync<bool>(connection, Exists, cancellationToken, ("name", previous)))
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(previous)} RENAME TO {Quote(database)}", cancellationToken);
        }

        await DropDatabaseAsync(connection, organization, previous, cancellationToken);
        await ExecuteAsync(connection, EndSessions, cancellationToken, ("databases", new[] { database, restored }));

        // The organization's database may be gone (the case a restore is for): the restored one just takes its name.
        if (!await ExecuteScalarAsync<bool>(connection, Exists, cancellationToken, ("name", database)))
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(restored)} RENAME TO {Quote(database)}", cancellationToken);
            return;
        }

        await ExecuteAsync(connection, $"ALTER DATABASE {Quote(database)} RENAME TO {Quote(previous)}", cancellationToken);
        try
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(restored)} RENAME TO {Quote(database)}", cancellationToken);
        }
        catch
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(previous)} RENAME TO {Quote(database)}", CancellationToken.None);
            throw;
        }

        await DropDatabaseAsync(connection, organization, previous, cancellationToken);
    }

    /// <summary>
    /// Whether the database a backup is restored into (<c>&lt;database&gt;$rst</c>) exists: a restore interrupted before
    /// the restored database took the organization's name (review R5-N08).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public async Task<bool> RestoreDatabaseExistsAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        return await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", organization.DatabaseName + RestoreSuffix));
    }

    /// <summary>
    /// Drops the database a replacement renamed aside (<c>&lt;database&gt;$old</c>), only while the organization's own
    /// database exists: a replacement interrupted after the restored database took the name (review R5-N08) left the old
    /// data, which is no longer the organization's.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task DropReplacedDatabaseAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        if (await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", organization.DatabaseName)))
        {
            await DropDatabaseAsync(connection, organization, organization.DatabaseName + PreviousSuffix, cancellationToken);
        }
    }

    /// <summary>
    /// Drops a database the organization's restore left (it never holds the organization's data in service).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database (only one with a suffix of a restore).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task DropRestoreDatabaseAsync(Organization organization, string database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (database != organization.DatabaseName + RestoreSuffix)
        {
            throw new ArgumentException("Only the database of a restore is dropped here.", nameof(database));
        }

        await using var connection = await OpenAsync(null, cancellationToken);
        await DropDatabaseAsync(connection, organization, database, cancellationToken);
    }

    /// <summary>
    /// Whether anybody worked in the organization's database, or in one a restore left beside it (audit DB-01): it holds
    /// people, entries of the audit trail or what a module declares as work (<see cref="Modules.ModuleData.Work"/>). A creation that failed left none; a registry row somebody set back
    /// to <see cref="OrganizationState.Creating"/> names a database that does, and that one is never removed.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when one of its databases holds somebody's work.</returns>
    public async Task<bool> HoldsWorkAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        IReadOnlyList<string> tables;
        await using (var context = Unconnected())
        {
            tables = MasterTables.NamesOf(context.Model, DataPlacement.Work);
        }

        List<string> existing = [];
        await using (var connection = await OpenAsync(null, cancellationToken))
        {
            foreach (var database in DatabasesOf(organization))
            {
                if (await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", database)))
                {
                    existing.Add(database);
                }
            }
        }

        foreach (var database in existing)
        {
            await using var inside = await OpenAsync(database, cancellationToken);
            foreach (var table in tables)
            {
                if (await ExecuteScalarAsync<bool>(inside, "SELECT to_regclass(@name) IS NOT NULL", cancellationToken, ("name", "public." + table))
                    && await ExecuteScalarAsync<bool>(inside, $"SELECT EXISTS (SELECT 1 FROM public.{Quote(table)})", cancellationToken))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Drops the organization's database (ending its connections), the ones a restore left and its roles, whatever of
    /// them exists. Whether it may be is the caller's decision (<c>OrganizationProvisioning.RemoveAsync</c>); only a
    /// database of an organization of this cabinet by its name is dropped at all, and nothing when one of the names is
    /// another organization's.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">One of the names belongs to another organization.</exception>
    public async Task DropAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var separate = databases.HasRoles(organization);
        await EnsureNobodyElsesAsync(organization, DatabasesOf(organization), cancellationToken);
        databases.ClearPoolsOf(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        foreach (var database in DatabasesOf(organization))
        {
            await DropDatabaseAsync(connection, organization, database, cancellationToken);
        }

        if (separate)
        {
            await ExecuteAsync(connection, $"DROP ROLE IF EXISTS {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))}", cancellationToken);
            await ExecuteAsync(connection, $"DROP ROLE IF EXISTS {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))}", cancellationToken);
        }
    }

    /// <summary>
    /// Lets the accounts of the cabinet connect to the master (audit DB-05), as its owner: before the administration
    /// account or the log's opens anything there. Nobody but them needs it once
    /// <see cref="CloseMasterAsync"/> took the right from <c>PUBLIC</c>, so an account the settings name anew must get it
    /// first. An owner that does not own the database grants nothing (the right through <c>PUBLIC</c> stays then).
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="logs">The connection string of the log (<c>ConnectionStrings:Logs</c>), if the settings have one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task AdmitToMasterAsync(MasterDatabase master, string? logs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        await using var connection = await OpenMasterAsync(master, cancellationToken);
        foreach (var account in await ReadMasterAccountsAsync(connection, master, logs, cancellationToken))
        {
            await TryChangePrivilegesAsync(connection, $"GRANT CONNECT, TEMPORARY ON DATABASE {Quote(connection.Database)} TO {Quote(account)}", cancellationToken);
        }
    }

    /// <summary>
    /// Closes the master to every account but the cabinet's (audit DB-05), as its owner: <c>CONNECT</c> and
    /// <c>TEMPORARY</c> are taken from <c>PUBLIC</c>, which holds both in a new database, so an organization's roles — or
    /// another application's on the same server — do not even open the database of the accounts and the keys. Read back
    /// from the database's privileges, defaults included.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="logs">The connection string of the log, if the settings have one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when it is closed, else the statements the database's owner or a superuser runs
    /// (the account of <c>ConnectionStrings:Database</c> does not own it).</returns>
    public async Task<string?> CloseMasterAsync(MasterDatabase master, string? logs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        await using var connection = await OpenMasterAsync(master, cancellationToken);
        var database = Quote(connection.Database);
        const string Revoke = "REVOKE CONNECT, TEMPORARY ON DATABASE";
        await TryChangePrivilegesAsync(connection, $"{Revoke} {database} FROM PUBLIC", cancellationToken);

        const string Open = """
            SELECT EXISTS (
                SELECT 1 FROM pg_database d, aclexplode(coalesce(d.datacl, acldefault('d', d.datdba))) a
                WHERE d.datname = current_database() AND a.grantee = 0 AND a.privilege_type IN ('CONNECT', 'TEMPORARY'))
            """;
        if (!await ExecuteScalarAsync<bool>(connection, Open, cancellationToken))
        {
            return null;
        }

        var accounts = await ReadMasterAccountsAsync(connection, master, logs, cancellationToken);
        if (master.SeparateRole)
        {
            accounts.Add(master.ApplicationRole);
        }

        return $"GRANT CONNECT, TEMPORARY ON DATABASE {database} TO {string.Join(", ", accounts.Select(Quote))}; {Revoke} {database} FROM PUBLIC;";
    }

    /// <summary>
    /// Creates or repairs the master database's application role (<see cref="MasterDatabase.ApplicationRole"/>) with the
    /// administration account, before anything opens the application's connection: <c>LOGIN</c>, the connection limit
    /// and, only when the server refuses the derived password (a new role, a new owner's password), its SCRAM verifier.
    /// Refused (the start stops): a name PostgreSQL would cut, an owner's account of that very name, and an existing
    /// role with <c>SUPERUSER</c>, <c>CREATEDB</c>, <c>CREATEROLE</c>, <c>REPLICATION</c> or <c>BYPASSRLS</c>. Nothing
    /// happens when the master has no role of its own.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="connectionLimit">The role's connection limit (<see cref="DatabaseOptions.ApplicationConnectionLimit"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task EnsureMasterRoleAsync(MasterDatabase master, int connectionLimit, CancellationToken cancellationToken)
        => EnsureMasterRoleAsync(master, connectionLimit, onlyAdd: false, cancellationToken);

    /// <summary>
    /// Creates or repairs the master database's application role
    /// (<see cref="EnsureMasterRoleAsync(MasterDatabase, int, CancellationToken)"/>). An operator's command (review
    /// R5-Z05), whose version or settings may be other than those of the servers running, never lowers the connection
    /// limit those servers work with.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="connectionLimit">The role's connection limit (<see cref="DatabaseOptions.ApplicationConnectionLimit"/>).</param>
    /// <param name="onlyAdd">Whether a higher limit the role has stays (the operator's repair).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task EnsureMasterRoleAsync(MasterDatabase master, int connectionLimit, bool onlyAdd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (!master.SeparateRole)
        {
            return;
        }

        var role = master.ApplicationRole;
        if (Encoding.UTF8.GetByteCount(role) > MaxRoleNameBytes)
        {
            throw new InvalidOperationException(
                $"The master database {master.DatabaseName} has too long a name for its application role {role} (PostgreSQL names have at most {MaxRoleNameBytes} bytes): give the master database a name of at most {MaxRoleNameBytes - 4} bytes, or set Database:SeparateRole=false.");
        }

        if (string.Equals(master.OwnerName, role, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The account of ConnectionStrings:Database is {role}, the name of the master database's application role: the owner of the master database must be another account (docs/DEPLOYMENT.md).");
        }

        await using var connection = await OpenAsync(null, cancellationToken);
        if (onlyAdd && await ExecuteScalarAsync<int>(connection, "SELECT coalesce((SELECT rolconnlimit FROM pg_roles WHERE rolname = @role), 0)", cancellationToken, ("role", role)) is var current)
        {
            // -1: no limit.
            connectionLimit = current < 0 ? current : Math.Max(current, connectionLimit);
        }

        await EnsureRoleAsync(connection, role, master.ApplicationPassword!, true, connectionLimit, master.DatabaseName, ApplicationRoleSettings, cancellationToken);
    }

    /// <summary>
    /// Makes sure that nothing of the master's application role runs as the owner (review R2-B01), before the owner's
    /// migration: takes <c>CREATE</c> on the schema <c>public</c> and on the database from <c>PUBLIC</c> and the role, as far
    /// as the owner may (what remains is refused by <see cref="GrantMasterAsync(MasterDatabase, CancellationToken)"/>), then
    /// refuses a master where the role owns anything that could run or may create in another schema
    /// (<see cref="ApplicationRoleObjects.RefuseAsync"/>; a large object or a default privilege of the role is a warning,
    /// which stops neither the start nor an operator's command: review R2-D02). Nothing happens when the master has no
    /// role of its own.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="onlyAdd">Whether nothing is revoked and no privilege refused, only the objects (the operator's
    /// repair).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role owns something there, or may create in such a schema.</exception>
    public async Task SecureMasterAsync(MasterDatabase master, bool onlyAdd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (!master.SeparateRole)
        {
            return;
        }

        if (!onlyAdd)
        {
            await using var connection = await OpenMasterAsync(master, cancellationToken);

            // A new server has no such role yet: naming it would fail the revocation from PUBLIC too.
            var exists = await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role::name)", cancellationToken, ("role", master.ApplicationRole));
            var grantees = exists ? $"PUBLIC, {Quote(master.ApplicationRole)}" : "PUBLIC";
            await TryChangePrivilegesAsync(connection, $"REVOKE CREATE ON SCHEMA public FROM {grantees}", cancellationToken);
            await TryChangePrivilegesAsync(connection, $"REVOKE CREATE ON DATABASE {Quote(master.DatabaseName)} FROM {grantees}", cancellationToken);
        }

        await RefuseObjectsInMasterAsync(master, onlyAdd, logger ?? NullLogger<OrganizationDatabaseAdmin>.Instance, cancellationToken);
    }

    /// <summary>
    /// Creates the master database when it does not exist yet (review R5-N07: a new server's first start), with the
    /// administration account — the owner of <c>ConnectionStrings:Database</c> has no <c>CREATEDB</c> — and owned by that
    /// owner. The master is tried first, as its owner: only when the server says it does not exist is the maintenance
    /// database <c>postgres</c> opened at all (review R5-Z03: an existing cabinet needs no line of <c>pg_hba.conf</c> for
    /// it). Servers starting at once take turns there under a lock of their own, and whoever comes second finds the
    /// database; the start's lock is then taken in the master, the same for all of them. Creating a database another role owns needs
    /// the right to <c>SET ROLE</c> to it (PostgreSQL 16+): when the administration account lacks it, it takes a membership
    /// without inheritance for the statement (it may, holding <c>ADMIN OPTION</c> on the owner's role — a role it created)
    /// and gives it back after. Without that right the start stops with the statement a superuser runs instead.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the database was created, <see langword="false"/> when it existed.</returns>
    public async Task<bool> EnsureMasterDatabaseAsync(MasterDatabase master, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (await MasterExistsAsync(master, cancellationToken))
        {
            return false;
        }

        await using var connection = await OpenAsync("postgres", cancellationToken);

        // Nothing is created on a server the cabinet cannot run on (review R5-N10).
        if (DatabaseInitializer.ServerVersionRefusal(await ExecuteScalarAsync<int>(connection, "SELECT current_setting('server_version_num')::int", cancellationToken)) is { } tooOld)
        {
            throw new InvalidOperationException(tooOld);
        }

        // Released with the connection (it has no pool).
        await ExecuteAsync(connection, "SELECT pg_advisory_lock(hashtextextended(@key, 0))", cancellationToken, ("key", $"odc.master-creation:{master.DatabaseName}"));
        if (await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", master.DatabaseName)))
        {
            return false;
        }

        var database = Quote(master.DatabaseName);
        var owner = master.OwnerName ?? throw new InvalidOperationException(
            $"The master database {master.DatabaseName} does not exist and ConnectionStrings:Database names no account to own it: create it (CREATE DATABASE {database} OWNER <the owner's account>) and start again.");
        var superuserStatement = DatabaseStatement(master.DatabaseName, owner, await ReadLocaleAsync(connection, cancellationToken));
        if (!await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @owner)", cancellationToken, ("owner", owner)))
        {
            throw new InvalidOperationException(
                $"The master database {master.DatabaseName} does not exist, nor does its owner's account {owner} (ConnectionStrings:Database): create the account first (docs/DEPLOYMENT.md), then start again.");
        }

        if (await ExecuteScalarAsync<bool>(connection, "SELECT current_user = @owner::name OR pg_has_role(current_user, @owner::name, 'SET')", cancellationToken, ("owner", owner)))
        {
            await CreateMasterAsync();
            return true;
        }

        try
        {
            await ExecuteAsync(connection, $"GRANT {Quote(owner)} TO CURRENT_USER WITH INHERIT FALSE, SET TRUE", cancellationToken);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            throw new InvalidOperationException(
                $"The master database {master.DatabaseName} does not exist, and the administration account may not create it for {owner} (it holds no ADMIN OPTION on that role). Let a superuser run: {superuserStatement}; then start again (docs/DEPLOYMENT.md).",
                refused);
        }

        try
        {
            await CreateMasterAsync();
        }
        finally
        {
            // Only the membership this account granted itself goes; one another role granted stays.
            await ExecuteAsync(connection, $"REVOKE {Quote(owner)} FROM CURRENT_USER", CancellationToken.None);
        }

        return true;

        // Creates the database; a refusal is the missing CREATEDB, whichever way the account may act for the owner.
        async Task CreateMasterAsync()
        {
            try
            {
                await ExecuteAsync(connection, superuserStatement, cancellationToken);
            }
            catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
            {
                throw new InvalidOperationException(
                    $"The master database {master.DatabaseName} does not exist, and the account that would create it holds no CREATEDB (set ConnectionStrings:Administration to the administration account). Or let a superuser run: {superuserStatement}; then start again (docs/DEPLOYMENT.md).",
                    refused);
            }
        }
    }

    /// <summary>
    /// Sets the privileges of the master database's application role, as the owner inside the master (after its
    /// migration, at every start and before an operator's command): it connects, uses the schema, reads and writes the
    /// data of the tables of the master's model and every sequence, only reads and adds entries of the platform's audit
    /// trail, keys of the Data Protection key ring and the platform's secrets, only reads the migrations' history and has
    /// nothing of any other table (the log; <see cref="MasterAccessOf"/>); no <c>CREATE</c> on the schema or the database. The grants
    /// follow the model at every start, so no default privileges are left: a table the owner creates later — the log's,
    /// which the sink may create at any time (review R2-X01) — gives the role nothing until a start that knows it.
    /// A master where the role owns anything that could run is refused, by an operator's repair too (review R2-B01).
    /// <c>CREATE</c> on the schema is taken from <c>PUBLIC</c> (review R2-X04: a database brought from PostgreSQL 14 or
    /// older keeps that grant, and whoever may create there may put a table or function of their own in the way of the
    /// cabinet's), and on the database from <c>PUBLIC</c> and the role (review R2-A02: a schema named like the owner comes
    /// before <c>public</c> in the owner's search path). Refused (the start stops): an application role that is the owner or a member of the owner's role or of
    /// the role owning <c>audit_entries</c> (the trigger <c>audit_entries_append_only</c> would let it delete) or of any
    /// other role (review R2-X04: whatever that role may do, now or later, the requests could; the account that created
    /// the role is a member of it, never the other way round), one that still holds
    /// what it must not after the revocation (a grant to <c>PUBLIC</c>, a grant on a table of another owner), one that may
    /// still create in the schema or schemas in the database, and one that may not connect or use the schema when
    /// the owner may not grant it (the owner does not own the database or the schema; <c>PUBLIC</c>'s other rights are left
    /// as they are). The grants, the revocations and their check are one transaction, so another server's requests never see
    /// the trail writable.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task GrantMasterAsync(MasterDatabase master, CancellationToken cancellationToken)
        => GrantMasterAsync(master, onlyAdd: false, cancellationToken);

    /// <summary>
    /// Sets the privileges of the master database's application role (<see cref="GrantMasterAsync(MasterDatabase, CancellationToken)"/>).
    /// The start applies the whole rule, having migrated the master to its version; an operator's command (reviews R2-Y04 =
    /// R5-Y02, R5-Z05), which may run beside servers of another version and before its own <c>migrate</c>, only adds what its
    /// model needs. It takes nothing away and refuses no excess: a table this version only reads and adds to may be one the
    /// servers of the version before it still update, and one its model does not know may be a newer or an older version's.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="onlyAdd">Whether nothing is revoked and no excess checked: the operator's repair.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task GrantMasterAsync(MasterDatabase master, bool onlyAdd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (!master.SeparateRole)
        {
            return;
        }

        var role = master.ApplicationRole;
        var app = Quote(role);
        var appParameter = ("app", (object)role);
        MasterTables model;
        await using (var context = master.OwnerContext(databases.MigrationTimeout))
        {
            model = MasterTables.Of(context.Model);
        }

        await using var connection = await OpenMasterAsync(master, cancellationToken);

        // The columns of the registry the role may change, and those it may although it must not (audit DB-01).
        const string RegistryColumns = """
            SELECT coalesce(array_agg(attname::text ORDER BY attnum), '{}') FROM pg_attribute
            WHERE attrelid = format('public.%I', @table)::regclass AND attnum > 0 AND NOT attisdropped AND attname = ANY(@writable)
            """;
        const string RegistryExcess = """
            SELECT coalesce(string_agg(attname::text, ', ' ORDER BY attnum), '') FROM pg_attribute
            WHERE attrelid = format('public.%I', @table)::regclass AND attnum > 0 AND NOT attisdropped AND NOT attname = ANY(@writable)
              AND has_column_privilege(@app::name, attrelid, attnum, 'UPDATE')
            """;
        const string Owning = "SELECT current_user = @app::name OR pg_has_role(@app::name, current_user, 'MEMBER') OR coalesce((SELECT pg_has_role(@app::name, relowner, 'MEMBER') FROM pg_class WHERE oid = to_regclass('audit_entries')), false)";
        if (await ExecuteScalarAsync<bool>(connection, Owning, cancellationToken, appParameter))
        {
            throw new InvalidOperationException(
                $"The master database's application role {role} is its owner's account or a member of the owner's role (or of the role that owns audit_entries): it could delete the platform's audit trail. Revoke that membership (REVOKE <owner> FROM \"{role}\") or name another owner in ConnectionStrings:Database, then start again.");
        }

        if (!onlyAdd)
        {
            await RefuseMembershipsAsync(connection, role, cancellationToken);
        }

        await RefuseObjectsInMasterAsync(master, onlyAdd, logger ?? NullLogger<OrganizationDatabaseAdmin>.Instance, cancellationToken);
        await GrantOrCheckAsync(
            connection,
            $"GRANT CONNECT ON DATABASE {Quote(master.DatabaseName)} TO {app}",
            "SELECT has_database_privilege(@app::name, current_database(), 'CONNECT')",
            $"The owner of ConnectionStrings:Database may not let {role} connect to the database {master.DatabaseName} (it does not own it): let the database's owner run GRANT CONNECT ON DATABASE \"{master.DatabaseName}\" TO \"{role}\", then start again.",
            role,
            cancellationToken);
        await GrantOrCheckAsync(
            connection,
            $"GRANT USAGE ON SCHEMA public TO {app}",
            "SELECT has_schema_privilege(@app::name, 'public', 'USAGE')",
            $"The owner of ConnectionStrings:Database may not let {role} use the schema public of {master.DatabaseName} (it does not own it): let the schema's owner run GRANT USAGE ON SCHEMA public TO \"{role}\", then start again.",
            role,
            cancellationToken);

        if (!onlyAdd)
        {
            await GrantOrCheckAsync(
                connection,
                $"REVOKE CREATE ON SCHEMA public FROM PUBLIC, {app}",
                "SELECT NOT has_schema_privilege(@app::name, 'public', 'CREATE')",
                $"The master database's application role {role} may create tables and functions in the schema public of {master.DatabaseName} (a grant to PUBLIC, as databases made before PostgreSQL 15 have it), and the owner of ConnectionStrings:Database does not own the schema, so it cannot take that back. Let the schema's owner or a superuser run in that database: GRANT USAGE, CREATE ON SCHEMA public TO {Quote(master.OwnerName ?? "<the owner's account>")}; REVOKE CREATE ON SCHEMA public FROM PUBLIC; then start again (docs/DEPLOYMENT.md).",
                role,
                cancellationToken);
            await TryChangePrivilegesAsync(connection, $"REVOKE CREATE ON DATABASE {Quote(master.DatabaseName)} FROM PUBLIC, {app}", cancellationToken);
            await RefuseCreateOnDatabaseAsync(connection, role, master.OwnerName ?? "<the owner's account>", cancellationToken);
        }

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Every table of the schema (the master's are there once it is migrated: an operator's command may come first).
        // A table of another owner (a log another account of ConnectionStrings:Logs created) is left as it is: a REVOKE
        // without any privilege of it would fail; the check below still finds what the role holds there.
        var statements = new StringBuilder(onlyAdd
            ? string.Empty
            : $"""
            ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON TABLES FROM {app};
            ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON SEQUENCES FROM {app};

            """);
        statements.Append(CultureInfo.InvariantCulture, $"GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO {app};\n");
        foreach (var table in (await ReadMasterTablesAsync(connection, appParameter, cancellationToken)).Where(static t => t.Owned))
        {
            if (!onlyAdd)
            {
                statements.Append(CultureInfo.InvariantCulture, $"REVOKE ALL ON TABLE {Quote(table.Name)} FROM {app};\n");
            }

            var access = MasterAccessOf(table.Name, model);
            if (PrivilegesOf(access) is { } privileges)
            {
                statements.Append(CultureInfo.InvariantCulture, $"GRANT {privileges} ON TABLE {Quote(table.Name)} TO {app};\n");
            }

            if (access == MasterTableAccess.Registry)
            {
                // Only the columns there are: an operator's command may come before the migration that adds one.
                var columns = await ExecuteScalarAsync<string[]>(connection, RegistryColumns, cancellationToken, ("table", table.Name), ("writable", RegistryWritableColumns.ToArray()));
                statements.Append(CultureInfo.InvariantCulture, $"GRANT UPDATE ({string.Join(", ", columns.Select(Quote))}) ON TABLE {Quote(table.Name)} TO {app};\n");
            }
        }

        await ExecuteAsync(connection, statements.ToString(), cancellationToken);

        // What it must not hold, read back in the same transaction (through PUBLIC it may still). A command checks nothing:
        // the start of the version the servers run decides (reviews R2-Y04, R5-Z05).
        foreach (var table in onlyAdd ? [] : await ReadMasterTablesAsync(connection, appParameter, cancellationToken))
        {
            if (ExcessOf(MasterAccessOf(table.Name, model), table) is { } excess)
            {
                throw new InvalidOperationException(
                    $"The master database's application role {role} may still {excess} the table {table.Name} after the revocation (a grant to PUBLIC, or a grant of the table's owner when that is not the account of ConnectionStrings:Database): revoke it, then start again.");
            }

            if (MasterAccessOf(table.Name, model) == MasterTableAccess.Registry
                && await ExecuteScalarAsync<string>(connection, RegistryExcess, cancellationToken, appParameter, ("table", table.Name), ("writable", RegistryWritableColumns.ToArray())) is { Length: > 0 } columns)
            {
                throw new InvalidOperationException(
                    $"The master database's application role {role} may still change the columns {columns} of the table {table.Name} after the revocation (a grant to PUBLIC): whoever runs a statement as that role could have organizations' databases dropped or their keys lost. Revoke it (REVOKE UPDATE ON TABLE {Quote(table.Name)} FROM PUBLIC), then start again.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// A context of a database of the organization opened as its owner, with the migration command timeout.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database (null: the organization's own).</param>
    /// <returns>The context (the caller disposes it).</returns>
    public OrganizationDbContext OwnerContext(Organization organization, string? database = null)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization));
        if (database is not null)
        {
            connectionString.Database = database;
        }

        return new(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseNpgsql(connectionString.ConnectionString, npgsql => npgsql
                .MigrationsAssembly(ModelRules.MigrationsAssembly)
                .ExecutionStrategy(static dependencies => new DatabaseExecutionStrategy(dependencies))
                .CommandTimeout((int)databases.MigrationTimeout.TotalSeconds))
            .UseSnakeCaseNamingConvention()
            .Options);
    }

    /// <summary>
    /// A context of an organization's database that is never connected: its migrations and its model.
    /// </summary>
    /// <returns>The context (the caller disposes it).</returns>
    private static OrganizationDbContext Unconnected()
        => new(new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql("Host=localhost", static npgsql => npgsql.MigrationsAssembly(ModelRules.MigrationsAssembly)).UseSnakeCaseNamingConvention().Options);

    /// <summary>
    /// Quotes an identifier.
    /// </summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The quoted identifier.</returns>
    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// Quotes a string literal (role passwords cannot be parameters).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The literal.</returns>
    private static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>
    /// The databases an organization may have on the server: its own, the one a restore fills and the one it replaces.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>Their names.</returns>
    private static string[] DatabasesOf(Organization organization)
        => [organization.DatabaseName, organization.DatabaseName + RestoreSuffix, organization.DatabaseName + PreviousSuffix];

    /// <summary>
    /// Runs a command.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>A task.</returns>
    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Reads one value.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>The value.</returns>
    private static async Task<T> ExecuteScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// Grants a privilege when the connection's account may; a refusal (it does not own the object) or a grant that gives
    /// nothing (a warning only) is accepted when the role holds the privilege anyway (through <c>PUBLIC</c>).
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="grant">The grant.</param>
    /// <param name="check">The query whether the role holds the privilege (parameter <c>@app</c>).</param>
    /// <param name="refusal">The message when it does not.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task GrantOrCheckAsync(NpgsqlConnection connection, string grant, string check, string refusal, string role, CancellationToken cancellationToken)
    {
        await TryChangePrivilegesAsync(connection, grant, cancellationToken);
        if (!await ExecuteScalarAsync<bool>(connection, check, cancellationToken, ("app", role)))
        {
            throw new InvalidOperationException(refusal);
        }
    }

    /// <summary>
    /// Runs a <c>GRANT</c> or <c>REVOKE</c> that an account without rights on the object may not run: the refusal is
    /// nothing yet, since the caller checks what the role holds afterwards (PostgreSQL often only warns, too).
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task TryChangePrivilegesAsync(NpgsqlConnection connection, string statement, CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteAsync(connection, statement, cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // Checked by the caller.
        }
    }

    /// <summary>
    /// Refuses an application role that may create schemas in the connection's database (review R2-A02), the master's or an
    /// organization's: a schema named like the owner's account comes before <c>public</c> in the owner's search path, so
    /// its functions would run as the owner at the next migration. Whoever granted it is named with the statement: a
    /// revocation by the owner, or by a superuser acting as the owner, leaves another account's grant in place.
    /// </summary>
    /// <param name="connection">A connection inside the database.</param>
    /// <param name="role">The application role.</param>
    /// <param name="owner">The account that should own the database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role may.</exception>
    private static async Task RefuseCreateOnDatabaseAsync(NpgsqlConnection connection, string role, string owner, CancellationToken cancellationToken)
    {
        const string Remedy = """
            SELECT CASE WHEN has_database_privilege(@app::name, d.oid, 'CREATE') THEN coalesce(
                (SELECT string_agg(DISTINCT format('SET ROLE %I; REVOKE CREATE ON DATABASE %I FROM %s; RESET ROLE;', pg_get_userbyid(a.grantor), d.datname,
                                                   CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE quote_ident(pg_get_userbyid(a.grantee)::text) END), ' ')
                 FROM aclexplode(d.datacl) a
                 WHERE a.privilege_type = 'CREATE' AND NOT pg_has_role(@app::name, d.datdba, 'USAGE')
                   AND CASE WHEN a.grantee = 0 THEN true ELSE pg_has_role(@app::name, a.grantee, 'USAGE') END),
                format('ALTER DATABASE %I OWNER TO %I;', d.datname, @owner::text)) ELSE '' END
            FROM pg_database d WHERE d.datname = current_database()
            """;
        if (await ExecuteScalarAsync<string>(connection, Remedy, cancellationToken, ("app", role), ("owner", owner)) is { Length: > 0 } remedy)
        {
            throw new InvalidOperationException(
                $"The application role {role} may create schemas in the database {connection.Database}, and the start cannot take that back (the database is another account's, or another account granted it): what it puts there would run as the database's owner. Let a superuser run: {remedy} Then start again (docs/DEPLOYMENT.md).");
        }
    }

    /// <summary>
    /// The encoding and locale of a new database, as clauses of <c>CREATE DATABASE</c>: those of <c>template1</c>, which a
    /// database without a named template gets, where they differ from those of <c>template0</c> (an administrator who
    /// replaced <c>template1</c>) — so copying <c>template0</c> (<see cref="DatabaseStatement"/>) changes neither how text
    /// is sorted nor how it is compared.
    /// </summary>
    /// <param name="connection">A connection to the server.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clauses, beginning with a space, or an empty text.</returns>
    private static Task<string> ReadLocaleAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string Locale = """
            WITH template AS (
                SELECT d.datname, d.encoding, d.datcollate, d.datctype, d.datlocprovider,
                       d.datlocale AS locale, d.daticurules AS rules
                FROM pg_database d WHERE d.datname IN ('template0', 'template1'))
            SELECT coalesce((
                SELECT format(' ENCODING %L LC_COLLATE %L LC_CTYPE %L', pg_encoding_to_char(t.encoding), t.datcollate, t.datctype)
                    || CASE t.datlocprovider
                           WHEN 'i' THEN format(' LOCALE_PROVIDER icu ICU_LOCALE %L', t.locale) || CASE WHEN t.rules <> '' THEN format(' ICU_RULES %L', t.rules) ELSE '' END
                           WHEN 'b' THEN format(' LOCALE_PROVIDER builtin BUILTIN_LOCALE %L', t.locale)
                           ELSE ' LOCALE_PROVIDER libc'
                       END
                FROM template t JOIN template o ON o.datname = 'template0'
                WHERE t.datname = 'template1'
                  AND (t.encoding, t.datcollate, t.datctype, t.datlocprovider, t.locale, t.rules)
                      IS DISTINCT FROM (o.encoding, o.datcollate, o.datctype, o.datlocprovider, o.locale, o.rules)), '')
            """;
        return ExecuteScalarAsync<string>(connection, Locale, cancellationToken);
    }

    /// <summary>
    /// Refuses a role of the cabinet's databases that is a member of another role (review R2-X04): it could do whatever
    /// that role may — read server files, end other sessions, work in another database —, also what is granted to it
    /// later, so no list of dangerous roles is kept. The cabinet makes none of its roles a member of anything; the
    /// administration account is a member of them, the other way round.
    /// </summary>
    /// <param name="connection">A connection to the server.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role is a member of another one (the message names every one).</exception>
    private static async Task RefuseMembershipsAsync(NpgsqlConnection connection, string role, CancellationToken cancellationToken)
    {
        const string Memberships = """
            SELECT coalesce(string_agg(DISTINCT quote_ident(pg_get_userbyid(roleid)::text), ', '), '')
            FROM pg_auth_members WHERE member = (SELECT oid FROM pg_roles WHERE rolname = @role)
            """;
        if (await ExecuteScalarAsync<string>(connection, Memberships, cancellationToken, ("role", role)) is { Length: > 0 } roles)
        {
            throw new InvalidOperationException(
                $"The role {role} is a member of {roles}: the requests it serves could do whatever those roles may. A role of the cabinet's databases (an organization's, the master's application role) must belong to no other: run REVOKE {roles} FROM {Quote(role)} (the account that granted it or a superuser), then start again (docs/DEPLOYMENT.md).");
        }
    }

    /// <summary>
    /// Logs settings of a role that the cabinet did not make (audit DB-11).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="role">The role.</param>
    /// <param name="settings">The names of the settings (no values: whoever left them chose the text).</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The PostgreSQL role {Role} had settings the cabinet did not make: {Settings}. They are reset. Nobody but the role itself or an administrator of the server could set them: find out who did, and rotate the role's password if it was not you")]
    private static partial void LogForeignSettings(ILogger logger, string role, string settings);

    /// <summary>
    /// Whether the master database exists, asked by opening it as its owner (no other database is touched).
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the server answers that there is no such database; any other failure is the
    /// caller's.</returns>
    private static async Task<bool> MasterExistsAsync(MasterDatabase master, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return true;
        }
        catch (PostgresException missing) when (missing.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            return false;
        }
    }

    /// <summary>
    /// Refuses a master where the application role owns anything that could run or, at a start, may create in a schema
    /// beside <c>public</c> (<see cref="ApplicationRoleObjects.RefuseAsync"/>); a large object or a default privilege of
    /// the role is a warning (review R2-D02).
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="onlyAdd">Whether only the objects are looked for (the operator's repair).</param>
    /// <param name="log">Where the warnings go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static Task RefuseObjectsInMasterAsync(MasterDatabase master, bool onlyAdd, ILogger log, CancellationToken cancellationToken)
        => ApplicationRoleObjects.RefuseAsync(master.OwnerConnectionString, master.ApplicationRole, master.OwnerName ?? "<the owner's account>", ownedOnly: onlyAdd, log, cancellationToken);

    /// <summary>
    /// Reads the tables of the schema <c>public</c> of the master: whether the connection's account owns them (as a member
    /// of the owner's role) and what the application role holds there.
    /// </summary>
    /// <param name="connection">The owner's connection to the master.</param>
    /// <param name="app">The parameter <c>@app</c>: the application role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tables.</returns>
    private static async Task<List<(string Name, bool Owned, bool Select, bool Insert, bool Update, bool Delete, bool Truncate)>> ReadMasterTablesAsync(NpgsqlConnection connection, (string Name, object Value) app, CancellationToken cancellationToken)
    {
        const string Tables = """
            SELECT c.relname::text, pg_has_role(current_user, c.relowner, 'USAGE'),
                   has_table_privilege(@app::name, c.oid, 'SELECT'), has_table_privilege(@app::name, c.oid, 'INSERT'),
                   has_table_privilege(@app::name, c.oid, 'UPDATE'), has_table_privilege(@app::name, c.oid, 'DELETE'),
                   has_table_privilege(@app::name, c.oid, 'TRUNCATE')
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
            ORDER BY c.relname
            """;
        await using var command = new NpgsqlCommand(Tables, connection);
        command.Parameters.AddWithValue(app.Name, app.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var tables = new List<(string, bool, bool, bool, bool, bool, bool)>();
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6)));
        }

        return tables;
    }

    /// <summary>
    /// The privileges granted for an access.
    /// </summary>
    /// <param name="access">The access.</param>
    /// <returns>The privileges, or null for none.</returns>
    private static string? PrivilegesOf(MasterTableAccess access) => access switch
    {
        MasterTableAccess.ReadAndWrite => "SELECT, INSERT, UPDATE, DELETE",
        MasterTableAccess.ReadAndAdd or MasterTableAccess.Registry => "SELECT, INSERT",
        MasterTableAccess.Read => "SELECT",
        _ => null,
    };

    /// <summary>
    /// What the application role holds of a table beyond its access (it reads and writes the data of the model's tables:
    /// nothing is checked there).
    /// </summary>
    /// <param name="access">The access.</param>
    /// <param name="table">What the role holds of the table.</param>
    /// <returns>What it must not do (for the message), or null.</returns>
    private static string? ExcessOf(MasterTableAccess access, (string Name, bool Owned, bool Select, bool Insert, bool Update, bool Delete, bool Truncate) table)
    {
        var excess = new List<string>();
        if (table.Select && access == MasterTableAccess.None)
        {
            excess.Add("read");
        }

        if (table.Insert && access is MasterTableAccess.None or MasterTableAccess.Read)
        {
            excess.Add("add to");
        }

        if ((table.Update || table.Delete || table.Truncate) && access != MasterTableAccess.ReadAndWrite)
        {
            excess.Add("update, delete or truncate");
        }

        return excess.Count == 0 ? null : string.Join(", ", excess);
    }

    /// <summary>
    /// Keeps the audit trail of an organization's database append-only and its migrations' history read-only for the
    /// application role (review R5-07: a forged or deleted migration in the history makes the organization unavailable
    /// at the next start), whichever of them exists yet, and checks it — in the caller's transaction: right after the
    /// grants (the default privileges give the role every table the owner creates) and after every migration. It also
    /// checks that the role creates nothing: neither in the schema <c>public</c> (review R2-A01) nor schemas in the
    /// database (review R2-A02).
    /// </summary>
    /// <param name="connection">A connection inside the database (the administration account or the owner).</param>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role still holds such a privilege (through <c>PUBLIC</c> or a
    /// role it belongs to).</exception>
    private static async Task RestrictOrganizationAppAsync(NpgsqlConnection connection, Organization organization, CancellationToken cancellationToken)
    {
        var (role, owner) = (OrganizationDatabases.AppRole(organization.DatabaseName), OrganizationDatabases.OwnerRole(organization.DatabaseName));
        var app = Quote(role);
        if (await ExecuteScalarAsync<bool>(connection, "SELECT has_schema_privilege(@app::name, 'public', 'CREATE')", cancellationToken, ("app", role)))
        {
            throw new InvalidOperationException(
                $"The application role {role} may create tables and functions in the schema public of {connection.Database} (a grant to PUBLIC, as databases brought from PostgreSQL 14 or older have it), which would run as the database's owner, and {owner} does not own the schema, so the start cannot take that back. {SchemaRemedy(connection.Database, owner, role)}");
        }

        await RefuseCreateOnDatabaseAsync(connection, role, owner, cancellationToken);

        // The trail and its chain (the links and the sealed checkpoints): read and added to only.
        foreach (var table in AppendOnlyTables)
        {
            if (await ExecuteScalarAsync<bool>(connection, $"SELECT to_regclass('{table}') IS NOT NULL", cancellationToken))
            {
                await ExecuteAsync(connection, $"REVOKE UPDATE, DELETE, TRUNCATE ON TABLE {table} FROM {app}", cancellationToken);
            }
        }

        if (await ExecuteScalarAsync<bool>(connection, $"SELECT to_regclass('\"{MigrationsHistory}\"') IS NOT NULL", cancellationToken))
        {
            await ExecuteAsync(connection, $"REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE \"{MigrationsHistory}\" FROM {app}", cancellationToken);
        }

        const string Held = """
            SELECT EXISTS (
                    SELECT 1 FROM unnest(ARRAY['audit_entries', 'audit_links', 'audit_checkpoints', 'audit_links_quarantine']) AS t(name)
                    WHERE coalesce(has_table_privilege(@app::name, to_regclass(t.name), 'UPDATE')
                                   OR has_table_privilege(@app::name, to_regclass(t.name), 'DELETE')
                                   OR has_table_privilege(@app::name, to_regclass(t.name), 'TRUNCATE'), false))
                OR coalesce(has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'INSERT')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'UPDATE')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'DELETE')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'TRUNCATE'), false)
            """;
        if (await ExecuteScalarAsync<bool>(connection, Held, cancellationToken, ("app", role)))
        {
            throw new InvalidOperationException(
                $"The application role {role} may still update, delete or truncate audit_entries, audit_links, audit_checkpoints or audit_links_quarantine or write the migrations' history of its database after the revocation (a grant to PUBLIC or to a role it belongs to, such as pg_write_all_data): revoke it, then start again.");
        }
    }

    /// <summary>
    /// What an operator runs when the schema <c>public</c> of an organization's database is not its owner's (review
    /// R2-A01: <c>pg_upgrade</c> from PostgreSQL 14 or older leaves it to the superuser), so the start can change nothing
    /// there.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="owner">The owner role.</param>
    /// <param name="role">The application role.</param>
    /// <returns>The sentences with the statements.</returns>
    private static string SchemaRemedy(string database, string owner, string role)
        => $"Let the schema's owner or a superuser run in the database {database}: GRANT USAGE, CREATE ON SCHEMA public TO {Quote(owner)}; GRANT USAGE ON SCHEMA public TO {Quote(role)}; REVOKE CREATE ON SCHEMA public FROM PUBLIC, {Quote(role)}; then start again or resume the organization (docs/DEPLOYMENT.md).";

    /// <summary>
    /// Makes the administration account a member of a role it created, so it can act as the owner (create its database,
    /// set its default privileges, drop it) and end the application role's connections without being a superuser.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task AddAdministrationToRoleAsync(NpgsqlConnection connection, string role, CancellationToken cancellationToken)
    {
        if (!await ExecuteScalarAsync<bool>(connection, "SELECT pg_has_role(current_user, @role, 'USAGE')", cancellationToken, ("role", role)))
        {
            await AsAdministratorOfAsync(connection, role, exists: true, () => ExecuteAsync(connection, $"GRANT {Quote(role)} TO CURRENT_USER", cancellationToken));
        }
    }

    /// <summary>
    /// Runs a change of a role that needs the administration account to administer it. Since PostgreSQL 16
    /// <c>CREATEROLE</c> covers only the roles an account created itself: after a move to another administration account
    /// (<c>ConnectionStrings:Administration</c>) — or the first one, where the master's owner created the roles before —
    /// the roles the previous one created are refused with a message that names the statement the operator runs and
    /// every role it is needed for (reviews R5-N07, R5-X05; docs/DEPLOYMENT.md). The same refusal of PostgreSQL has another
    /// cause when the account holds no <c>CREATEROLE</c> at all: it cannot create a role that does not exist yet, nor change
    /// one of its own, and the message says that instead of naming another creator.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="role">The role.</param>
    /// <param name="exists">Whether the role exists (else the change creates it).</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private static async Task AsAdministratorOfAsync(NpgsqlConnection connection, string role, bool exists, Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            var administrator = new NpgsqlConnectionStringBuilder(connection.ConnectionString).Username;
            List<string> reasons = [];
            if (!await ExecuteScalarAsync<bool>(connection, "SELECT rolcreaterole OR rolsuper FROM pg_roles WHERE rolname = current_user", CancellationToken.None))
            {
                reasons.Add($"it holds no CREATEROLE. Name the administration account in ConnectionStrings:Administration (without it the master's owner does this work), or let a superuser run ALTER ROLE \"{administrator}\" CREATEROLE");
            }

            if (exists && !await ExecuteScalarAsync<bool>(connection, "SELECT pg_has_role(current_user, @role::name, 'MEMBER WITH ADMIN OPTION')", CancellationToken.None, ("role", role)))
            {
                reasons.Add(
                    "since PostgreSQL 16 CREATEROLE covers only the roles an account created itself, and it holds no ADMIN OPTION on this one, which another account created "
                    + "(a former administration account, or the master's owner while ConnectionStrings:Administration was not set) or whose grant was revoked. "
                    + $"Let the account that created it (or a superuser) run GRANT \"{role}\" TO \"{administrator}\" WITH ADMIN OPTION, and the same for every other role it created "
                    + "(each organization's <database>_owner and <database>_app, the master's <master>_app)");
            }

            if (reasons.Count == 0)
            {
                reasons.Add($"PostgreSQL refused it ({exception.MessageText})");
            }

            throw new InvalidOperationException(
                $"The administration account {administrator} may not {(exists ? "administer" : "create")} the role {role}: {string.Join("; also, ", reasons)}. Then start again (docs/DEPLOYMENT.md, docs/ORGANIZATION-DATABASES.md).",
                exception);
        }
    }

    /// <summary>
    /// The statements that let only the organization's roles connect to one of its databases, and its application role do
    /// nothing else with it (review R2-A02: no schema of its own, no temporary table).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <returns>The statements.</returns>
    private static string ConnectPrivileges(Organization organization, string database)
        => $"REVOKE ALL ON DATABASE {Quote(database)} FROM PUBLIC; REVOKE CREATE, TEMPORARY ON DATABASE {Quote(database)} FROM {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))}; GRANT CONNECT, TEMPORARY ON DATABASE {Quote(database)} TO {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))}; GRANT CONNECT ON DATABASE {Quote(database)} TO {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))}";

    /// <summary>
    /// Reads the accounts of the settings that connect to the master beside its application role: the owner, the
    /// administration account and the log's when the log is kept in the master; those the server knows.
    /// </summary>
    /// <param name="connection">The owner's connection to the master.</param>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="logs">The connection string of the log, if the settings have one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    private async Task<List<string>> ReadMasterAccountsAsync(NpgsqlConnection connection, MasterDatabase master, string? logs, CancellationToken cancellationToken)
    {
        List<string?> named = [new NpgsqlConnectionStringBuilder(databases.AdministrationConnectionString()).Username];
        if (DatabaseOptions.LogsInTheMaster(master.OwnerConnectionString, logs))
        {
            named.Add(new NpgsqlConnectionStringBuilder(logs).Username);
        }

        const string Known = "SELECT coalesce(array_agg(rolname::text ORDER BY rolname), '{}') FROM pg_roles WHERE rolname = current_user OR rolname = ANY(@named)";
        return [.. await ExecuteScalarAsync<string[]>(connection, Known, cancellationToken, ("named", named.OfType<string>().ToArray()))];
    }

    /// <summary>
    /// Creates a database of the organization (owned by its owner role when it has one) with its connection privileges.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CreateDatabaseAsync(NpgsqlConnection connection, Organization organization, string database, CancellationToken cancellationToken)
    {
        var separate = databases.HasRoles(organization);
        await ExecuteAsync(
            connection,
            DatabaseStatement(database, separate ? OrganizationDatabases.OwnerRole(organization.DatabaseName) : null, await ReadLocaleAsync(connection, cancellationToken)),
            cancellationToken);
        if (separate)
        {
            await ExecuteAsync(connection, ConnectPrivileges(organization, database), cancellationToken);
        }
    }

    /// <summary>
    /// Creates or repairs the two roles of an organization (none when the cabinet creates no roles).
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task EnsureRolesAsync(NpgsqlConnection connection, Organization organization, CancellationToken cancellationToken)
    {
        if (!databases.HasRoles(organization))
        {
            return;
        }

        var database = organization.DatabaseName;
        await EnsureRoleAsync(connection, OrganizationDatabases.OwnerRole(database), secrets.UnprotectPassword(organization.Id, organization.OwnerPassword!), true, OwnerConnectionLimit, database, OwnerRoleSettings, cancellationToken);
        await EnsureRoleAsync(connection, OrganizationDatabases.AppRole(database), secrets.UnprotectPassword(organization.Id, organization.AppPassword!), organization.State != OrganizationState.Suspended, databases.AppConnectionLimit, database, ApplicationRoleSettings, cancellationToken);
        await AddAdministrationToRoleAsync(connection, OrganizationDatabases.OwnerRole(database), cancellationToken);
        await AddAdministrationToRoleAsync(connection, OrganizationDatabases.AppRole(database), cancellationToken);
        await RefuseMembershipsAsync(connection, OrganizationDatabases.OwnerRole(database), cancellationToken);
        await RefuseMembershipsAsync(connection, OrganizationDatabases.AppRole(database), cancellationToken);
    }

    /// <summary>
    /// Creates the roles, the database (only when <paramref name="createDatabase"/>) and the privileges, whatever of it is
    /// missing.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="createDatabase">Whether a missing database is created (a new organization) or an error (a repair).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task PrepareAsync(Organization organization, bool createDatabase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        var separate = databases.HasRoles(organization);

        await using (var connection = await OpenAsync(null, cancellationToken))
        {
            await EnsureRolesAsync(connection, organization, cancellationToken);

            if (!await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", database)))
            {
                if (!createDatabase)
                {
                    throw new InvalidOperationException($"The database {database} of the organization {organization.Code} is missing. It is not created again empty: restore it from a backup.");
                }

                await CreateDatabaseAsync(connection, organization, database, cancellationToken);
            }
            else if (separate)
            {
                await ExecuteAsync(connection, ConnectPrivileges(organization, database), cancellationToken);
            }
        }

        if (separate)
        {
            await GrantAsync(organization, database, cancellationToken);
        }
    }

    /// <summary>
    /// Sets the schema privileges and the owner's default privileges for the application role inside a database of the
    /// organization, then takes from it the writing of the audit trail and of the migrations' history
    /// (<see cref="RestrictOrganizationAppAsync"/>) and checks it — one transaction (review R5-07), so another server's
    /// requests never see the history or the trail writable in between. A schema that is not the owner's (review R2-A01: a
    /// database <c>pg_upgrade</c> brought from PostgreSQL 14 or older, where it stays the superuser's) changes nothing for
    /// these statements — PostgreSQL only warns —, so what the roles hold there is read back: the owner must create in it,
    /// the application role use it and create nothing, or the organization stays unavailable with the statements to run.
    /// It stays so, too, while the application role owns anything there that could run (review R2-B01), checked first: the statements
    /// below run with the administration account's and the owner's rights.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task GrantAsync(Organization organization, string database, CancellationToken cancellationToken)
    {
        var (ownerRole, appRole) = (OrganizationDatabases.OwnerRole(organization.DatabaseName), OrganizationDatabases.AppRole(organization.DatabaseName));
        var owner = Quote(ownerRole);
        var app = Quote(appRole);
        await ApplicationRoleObjects.RefuseAsync(databases.AdministrationConnectionString(database), appRole, ownerRole, ownedOnly: false, logger ?? NullLogger<OrganizationDatabaseAdmin>.Instance, cancellationToken);
        await using var inside = await OpenAsync(database, cancellationToken);

        // The grants before the revocation: the application role never loses the schema it uses through PUBLIC.
        var unusable = $"The schema public of the database {database} is not {ownerRole}'s, and the rights the organization's roles need there are missing. {SchemaRemedy(database, ownerRole, appRole)}";
        await GrantOrCheckAsync(
            inside,
            $"GRANT USAGE, CREATE ON SCHEMA public TO {owner}",
            "SELECT has_schema_privilege(@app::name, 'public', 'USAGE') AND has_schema_privilege(@app::name, 'public', 'CREATE')",
            unusable,
            ownerRole,
            cancellationToken);
        await GrantOrCheckAsync(inside, $"GRANT USAGE ON SCHEMA public TO {app}", "SELECT has_schema_privilege(@app::name, 'public', 'USAGE')", unusable, appRole, cancellationToken);
        await TryChangePrivilegesAsync(inside, $"REVOKE ALL ON SCHEMA public FROM PUBLIC; REVOKE CREATE ON SCHEMA public FROM {app}", cancellationToken);

        await using var transaction = await inside.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(
            inside,
            $"""
            ALTER DEFAULT PRIVILEGES FOR ROLE {owner} IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {app};
            ALTER DEFAULT PRIVILEGES FOR ROLE {owner} IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO {app};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {app};
            GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO {app};
            """,
            cancellationToken);
        await RestrictOrganizationAppAsync(inside, organization, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Creates a role or sets its attributes (<see cref="RoleStatement"/>); the password is set (as its SCRAM-SHA-256
    /// verifier, so the password itself never appears in a command or the server's statement log) only for a new role or
    /// when the server refuses the stored one as wrong — not at every start, and not for another refusal (review R4-X07):
    /// a locked role, a missing database or a full server say nothing against the password, and a server that does not
    /// answer fails the repair. An existing role with privileges an organization's role must not hold is refused.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="role">The role.</param>
    /// <param name="password">Its password.</param>
    /// <param name="login">Whether it may sign in.</param>
    /// <param name="connectionLimit">The most connections.</param>
    /// <param name="database">The organization's database (where the role signs in).</param>
    /// <param name="settings">The settings kept for the role (<see cref="ApplicationRoleSettings"/>,
    /// <see cref="OwnerRoleSettings"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task EnsureRoleAsync(NpgsqlConnection connection, string role, string password, bool login, int connectionLimit, string database, IReadOnlyList<(string Setting, string Value)> settings, CancellationToken cancellationToken)
    {
        var exists = await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role)", cancellationToken, ("role", role));
        if (exists && await ExecuteScalarAsync<bool>(connection, $"SELECT {ForbiddenAttributes} FROM pg_roles WHERE rolname = @role", cancellationToken, ("role", role)))
        {
            throw new InvalidOperationException($"The role {role} holds SUPERUSER, CREATEDB, CREATEROLE, REPLICATION or BYPASSRLS. A role of the cabinet's databases (an organization's, the master's application role) must not: a superuser has to remove them.");
        }

        var renew = !exists || await TrySignInAsync(role, password, database, cancellationToken) == PostgresErrorCodes.InvalidPassword;
        await AsAdministratorOfAsync(connection, role, exists, async () =>
        {
            // One transaction: no session of the role begins between the forgotten settings and its own (audit DB-11).
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await ExecuteAsync(connection, RoleStatement(role, exists, login, connectionLimit, renew ? ScramVerifier.Of(password) : null), cancellationToken);
            if (exists)
            {
                await ForgetSettingsAsync(connection, role, settings, cancellationToken);
            }

            foreach (var (setting, value) in settings)
            {
                await ExecuteAsync(connection, $"ALTER ROLE {Quote(role)} SET {setting} = {Literal(value)}", cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        });
    }

    /// <summary>
    /// Forgets every setting kept for a role, for all databases and for single ones (audit DB-11). A role may set its own
    /// defaults, so one stolen password could leave a <c>search_path</c> of its own or a switched-off
    /// <c>statement_timeout</c> behind for every later session; the start knows what its roles have and says what else it
    /// found.
    /// </summary>
    /// <param name="connection">The administration connection (in the transaction that sets the role's own settings).</param>
    /// <param name="role">The role.</param>
    /// <param name="own">The settings the cabinet keeps for it: one with another value is somebody else's.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ForgetSettingsAsync(NpgsqlConnection connection, string role, IReadOnlyList<(string Setting, string Value)> own, CancellationToken cancellationToken)
    {
        const string Settings = """
            SELECT coalesce(d.datname::text, ''), split_part(c.setting, '=', 1), substr(c.setting, strpos(c.setting, '=') + 1)
            FROM pg_db_role_setting s JOIN pg_roles r ON r.oid = s.setrole LEFT JOIN pg_database d ON d.oid = s.setdatabase
            CROSS JOIN LATERAL unnest(s.setconfig) AS c(setting)
            WHERE r.rolname = @role
            ORDER BY 1, 2
            """;
        List<(string Database, string Setting, string Value)> found = [];
        await using (var command = new NpgsqlCommand(Settings, connection))
        {
            command.Parameters.AddWithValue("role", role);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                found.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        if (found.Count == 0)
        {
            return;
        }

        await ExecuteAsync(connection, $"ALTER ROLE {Quote(role)} RESET ALL", cancellationToken);
        foreach (var database in found.Select(static s => s.Database).Where(static d => d.Length > 0).Distinct(StringComparer.Ordinal))
        {
            await ExecuteAsync(connection, $"ALTER ROLE {Quote(role)} IN DATABASE {Quote(database)} RESET ALL", cancellationToken);
        }

        var foreign = found.Where(s => s.Database.Length > 0 || !own.Contains((s.Setting, s.Value))).ToList();
        if (foreign.Count > 0)
        {
            LogForeignSettings(logger ?? NullLogger<OrganizationDatabaseAdmin>.Instance, role, string.Join(", ", foreign.Select(static s => s.Database.Length > 0 ? $"{s.Setting} (in {s.Database})" : s.Setting)));
        }
    }

    /// <summary>
    /// Drops a database if it exists, after ending the sessions the administration account may end there (the
    /// organization's roles, whose member it is, and its own). Only a database of an organization of this cabinet by its
    /// name (<see cref="OrganizationDatabases.IsOrganizationDatabase"/>, audit DB-01) that the registry gives to no other
    /// organization (review TEN-N1).
    /// </summary>
    /// <remarks>
    /// Not <c>WITH (FORCE)</c>: a non-superuser's forced drop must signal every backend of the database and fails
    /// (42501 "permission denied to terminate process") on one it may not signal — an autovacuum worker, which the
    /// server runs as no role a non-superuser holds, cleaning a database just migrated or restored. A plain drop has the
    /// server stop its autovacuum workers itself and wait up to five seconds for the ended sessions to go; a session of
    /// another role (an operator's psql) still makes it fail, as it should.
    /// </remarks>
    /// <param name="connection">The administration account's connection.</param>
    /// <param name="organization">The organization the database is dropped for.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The name is not one of an organization's database, or it belongs to
    /// another organization.</exception>
    private async Task DropDatabaseAsync(NpgsqlConnection connection, Organization organization, string database, CancellationToken cancellationToken)
    {
        if (!databases.IsOrganizationDatabase(database))
        {
            throw new InvalidOperationException($"The database {database} is not dropped: its name is not one of an organization of this cabinet ({databases.MasterDatabase}_org_…).");
        }

        await EnsureNobodyElsesAsync(organization, [database], cancellationToken);
        await ExecuteAsync(connection, EndSessions, cancellationToken, ("databases", new[] { database }));
        await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {Quote(database)}", cancellationToken);
    }

    /// <summary>
    /// Makes sure that no other organization of the registry has one of these databases, before one is dropped or renamed
    /// (review TEN-N1). The names of the scratch databases are no organization's by their form; this is the second line:
    /// the registry itself decides, read from the master as its owner under the lifecycle lock the caller holds. A master
    /// that does not exist or has no registry yet knows no other organization; any other failure is the caller's, and
    /// nothing is dropped.
    /// </summary>
    /// <param name="organization">The organization the databases are changed for.</param>
    /// <param name="names">The databases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">One of them belongs to another organization.</exception>
    private async Task EnsureNobodyElsesAsync(Organization organization, string[] names, CancellationToken cancellationToken)
    {
        await using var master = new NpgsqlConnection(databases.MasterConnectionString);
        try
        {
            await master.OpenAsync(cancellationToken);
        }
        catch (PostgresException missing) when (missing.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            return;
        }

        if (!await ExecuteScalarAsync<bool>(master, $"SELECT to_regclass('public.{RegistryTable}') IS NOT NULL", cancellationToken))
        {
            return;
        }

        const string Others = $"SELECT coalesce((SELECT string_agg(database_name || ' (' || code || ')', ', ' ORDER BY code) FROM public.{RegistryTable} WHERE id <> @id AND database_name = ANY(@names)), '')";
        var others = await ExecuteScalarAsync<string>(master, Others, cancellationToken, ("id", organization.Id), ("names", names));
        if (others.Length > 0)
        {
            throw new InvalidOperationException($"Nothing is dropped or renamed for the organization {organization.Code}: the registry gives {others} to another organization.");
        }
    }

    /// <summary>
    /// Signs a role in to a database and tells how the server refused it (review R4-X07: formerly any failure, a server
    /// that did not answer within five seconds too, counted as a wrong password). PostgreSQL checks the password before
    /// the rest: <c>28P01</c> refuses it, while <c>3D000</c> (no such database), <c>42501</c> (no <c>CONNECT</c>) and
    /// <c>28000</c> of a role without <c>LOGIN</c> come once it was accepted; <c>28000</c> is also the answer of
    /// <c>pg_hba.conf</c> and <c>53300</c> that of a server without a free connection, before or after the password.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="password">The password.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The SQL state of the refusal, or <see langword="null"/> when the role signed in. Any other failure (the
    /// server starting or shutting down, the network) is the caller's.</returns>
    private async Task<string?> TrySignInAsync(string role, string password, string database, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(databases.AdministrationConnectionString(database)) { Username = role, Password = password };
        try
        {
            await using var attempt = new NpgsqlConnection(builder.ConnectionString);
            await attempt.OpenAsync(cancellationToken);
            return null;
        }
        catch (PostgresException refused) when (refused.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification
            or PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.InsufficientPrivilege or PostgresErrorCodes.TooManyConnections)
        {
            return refused.SqlState;
        }
    }

    /// <summary>
    /// Whether a password is the role's (<see cref="SignInWithAsync"/>): the server signed the role in or refused it only
    /// for what it checks after the password.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="password">The password.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> for the role's password, <see langword="false"/> for a wrong one.</returns>
    /// <exception cref="InvalidOperationException">When the refusal does not tell.</exception>
    private async Task<bool> IsPasswordOfAsync(string role, string password, string database, CancellationToken cancellationToken)
    {
        switch (await TrySignInAsync(role, password, database, cancellationToken))
        {
            case null or PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.InsufficientPrivilege:
                return true;

            case PostgresErrorCodes.InvalidPassword:
                return false;

            case PostgresErrorCodes.InvalidAuthorizationSpecification when await IsLockedAsync(role, cancellationToken):
                return true;

            case var state:
                throw new InvalidOperationException($"The server does not tell whether the role {role} has its new password (it refused the sign-in with SQLSTATE {state}: pg_hba.conf or no free connection). The passwords are kept as they are; start again once the role can connect.");
        }
    }

    /// <summary>
    /// Whether a role may not sign in (<c>NOLOGIN</c>: a suspended organization's application role).
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> IsLockedAsync(string role, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(null, cancellationToken);
        return await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role AND NOT rolcanlogin)", cancellationToken, ("role", role));
    }

    /// <summary>
    /// Opens the master as its owner (no pool, the migrations' limit).
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The open connection.</returns>
    private async Task<NpgsqlConnection> OpenMasterAsync(MasterDatabase master, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString)
        {
            Pooling = false,
            CommandTimeout = (int)databases.MigrationTimeout.TotalSeconds,
        }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>
    /// Opens a connection with the administration account. Its commands get the migrations' limit: creating, dropping
    /// and renaming a database waits for a checkpoint of the server and can outlast the usual 30 seconds, and a command
    /// given up halfway would leave a restore or a deletion unfinished.
    /// </summary>
    /// <param name="database">The database (null: the administration connection's own).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The open connection.</returns>
    private async Task<NpgsqlConnection> OpenAsync(string? database, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.AdministrationConnectionString(database))
        {
            CommandTimeout = (int)databases.MigrationTimeout.TotalSeconds,
        }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
