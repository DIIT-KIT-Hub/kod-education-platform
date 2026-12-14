using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
/// (<see cref="EnsureMasterRoleAsync"/>, <see cref="GrantMasterAsync(MasterDatabase, CancellationToken)"/>).
/// </summary>
/// <remarks>
/// The owner role (<c>&lt;database&gt;_owner</c>) owns the database and runs the migrations; the application role
/// (<c>&lt;database&gt;_app</c>) reads and writes the data of the tables the owner creates (default privileges), without
/// DDL, only reads and adds entries of the audit trail and only reads the migrations' history (review R5-07). Nobody else may connect: <c>CONNECT</c> is revoked from
/// <c>PUBLIC</c>. Both roles get only <c>LOGIN</c>, a connection limit and a password; an existing role with more
/// (superuser, creating databases or roles, replication, bypassing row security) is refused, not changed — a
/// non-superuser cannot change those attributes and must not keep such a role.
/// </remarks>
/// <param name="databases">Where the databases are.</param>
/// <param name="secrets">Decrypts the passwords.</param>
public sealed class OrganizationDatabaseAdmin(OrganizationDatabases databases, OrganizationSecrets secrets)
{
    /// <summary>
    /// The suffix of the database a backup is restored into before it replaces the organization's one (the names stay
    /// within the 63 characters of PostgreSQL: <see cref="Organization.DatabaseNameMaxLength"/> + 4).
    /// </summary>
    public const string RestoreSuffix = "_rst";

    /// <summary>
    /// The suffix of the replaced database while a restored one takes its name.
    /// </summary>
    public const string PreviousSuffix = "_old";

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
    /// The tables of the master whose rows its application role only reads and adds (<see cref="MasterTableAccess.ReadAndAdd"/>):
    /// the platform's audit trail (review R5-Q05), the Data Protection key ring and the platform's secrets (review R2-X02:
    /// Data Protection only adds keys and revocations, <c>FileKeys</c> only adds the platform's key once).
    /// </summary>
    private static readonly string[] MasterReadAndAddTables = ["audit_entries", "data_protection_keys", "platform_secrets"];

    /// <summary>
    /// The latest migration of an organization's database (the schema every organization must have to answer requests).
    /// </summary>
    /// <returns>The migration identifier.</returns>
    public static string LatestMigration()
    {
        using var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>().UseNpgsql("Host=localhost", static npgsql => npgsql.MigrationsAssembly(ModelRules.MigrationsAssembly)).UseSnakeCaseNamingConvention().Options);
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
    /// What the master database's application role may do with a table of the master: the tables of the master's model
    /// read and write, but for the platform's audit trail, the Data Protection key ring and the platform's secrets, which
    /// it only reads and adds to (review R2-X02: a changed or removed key would forge a session key or destroy the key
    /// ring; nothing of the cabinet updates or deletes either), and the migrations' history, which it only reads; any
    /// other table — the log (review R2-X01), whatever an operator created — is the owner's alone.
    /// </summary>
    /// <param name="table">The table's name (in the schema <c>public</c>).</param>
    /// <param name="model">The tables of the master's model.</param>
    /// <returns>The access.</returns>
    public static MasterTableAccess MasterAccessOf(string table, IReadOnlySet<string> model)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(model);
        if (table == MigrationsHistory)
        {
            return MasterTableAccess.Read;
        }

        if (!model.Contains(table))
        {
            return MasterTableAccess.None;
        }

        return MasterReadAndAddTables.Contains(table, StringComparer.Ordinal) ? MasterTableAccess.ReadAndAdd : MasterTableAccess.ReadAndWrite;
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
    /// Brings the organization's database to the latest migration as its owner and keeps its audit trail append-only for
    /// the application role.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last applied migration.</returns>
    public Task<string> MigrateAsync(Organization organization, CancellationToken cancellationToken)
        => MigrateAsync(organization, null, cancellationToken);

    /// <summary>
    /// Brings a database of the organization (its own or the one a backup is restored into) to the latest migration as
    /// its owner and keeps its audit trail append-only for the application role.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database (null: the organization's own).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last applied migration.</returns>
    public async Task<string> MigrateAsync(Organization organization, string? database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var db = OwnerContext(organization, database);
        await KnownMigrations.EnsureAsync(db.Database, database ?? organization.DatabaseName, cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        if (organization.AppPassword is not null)
        {
            // Again after the migration: a table it created (the history of a new database, a trail a migration rebuilt)
            // got the default privileges. The application role reads and adds audit entries and reads the history.
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await db.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await RestrictOrganizationAppAsync(connection, OrganizationDatabases.AppRole(organization.DatabaseName), cancellationToken);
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
        if (organization.AppPassword is null)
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
        if (organization.AppPassword is null)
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
    /// Whether both roles sign in with these passwords (an interrupted rotation: were the new ones set?).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="ownerPassword">The owner's password.</param>
    /// <param name="appPassword">The application role's password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<bool> SignInWithAsync(Organization organization, string ownerPassword, string appPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        return await CanSignInAsync(OrganizationDatabases.OwnerRole(database), ownerPassword, database, cancellationToken)
            && (!organization.IsActive || await CanSignInAsync(OrganizationDatabases.AppRole(database), appPassword, database, cancellationToken));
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
            await DropDatabaseAsync(connection, scratch, cancellationToken);
            await CreateDatabaseAsync(connection, organization, scratch, cancellationToken);
        }

        if (Separate(organization))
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
    /// <param name="restored">The restored database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReplaceDatabaseAsync(Organization organization, string restored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var database = organization.DatabaseName;
        var previous = database + PreviousSuffix;
        databases.ClearPoolsOf(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        const string Exists = "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)";
        if (!await ExecuteScalarAsync<bool>(connection, Exists, cancellationToken, ("name", database))
            && await ExecuteScalarAsync<bool>(connection, Exists, cancellationToken, ("name", previous)))
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(previous)} RENAME TO {Quote(database)}", cancellationToken);
        }

        await DropDatabaseAsync(connection, previous, cancellationToken);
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

        await DropDatabaseAsync(connection, previous, cancellationToken);
    }

    /// <summary>
    /// Whether the database a backup is restored into (<c>&lt;database&gt;_rst</c>) exists: a restore interrupted before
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
    /// Drops the database a replacement renamed aside (<c>&lt;database&gt;_old</c>), only while the organization's own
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
            await DropDatabaseAsync(connection, organization.DatabaseName + PreviousSuffix, cancellationToken);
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
        await DropDatabaseAsync(connection, database, cancellationToken);
    }

    /// <summary>
    /// Drops the organization's database (ending its connections), the ones a restore left and its roles, whatever of
    /// them exists.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task DropAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        databases.ClearPoolsOf(organization);
        await using var connection = await OpenAsync(null, cancellationToken);
        foreach (var database in new[] { organization.DatabaseName, organization.DatabaseName + RestoreSuffix, organization.DatabaseName + PreviousSuffix })
        {
            await DropDatabaseAsync(connection, database, cancellationToken);
        }

        if (databases.SeparateRoles || organization.OwnerPassword is not null)
        {
            await ExecuteAsync(connection, $"DROP ROLE IF EXISTS {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))}", cancellationToken);
            await ExecuteAsync(connection, $"DROP ROLE IF EXISTS {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))}", cancellationToken);
        }
    }

    /// <summary>
    /// Creates or repairs the master database's application role (<see cref="MasterDatabase.ApplicationRole"/>) with the
    /// administration account, before anything opens the application's connection: <c>LOGIN</c>, the connection limit
    /// and, only when the derived password no longer signs in (a new role, a new owner's password), its SCRAM verifier.
    /// Refused (the start stops): a name PostgreSQL would cut, an owner's account of that very name, and an existing
    /// role with <c>SUPERUSER</c>, <c>CREATEDB</c>, <c>CREATEROLE</c>, <c>REPLICATION</c> or <c>BYPASSRLS</c>. Nothing
    /// happens when the master has no role of its own.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="connectionLimit">The role's connection limit (<see cref="DatabaseOptions.ApplicationConnectionLimit"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task EnsureMasterRoleAsync(MasterDatabase master, int connectionLimit, CancellationToken cancellationToken)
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
        await EnsureRoleAsync(connection, role, master.ApplicationPassword!, true, connectionLimit, master.DatabaseName, cancellationToken);
    }

    /// <summary>
    /// Creates the master database when it does not exist yet (review R5-N07: a new server's first start), with the
    /// administration account — the owner of <c>ConnectionStrings:Database</c> has no <c>CREATEDB</c> — and owned by that
    /// owner, connecting to the server's maintenance database <c>postgres</c>. Creating a database another role owns needs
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
        await using var connection = await OpenAsync("postgres", cancellationToken);
        if (await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", master.DatabaseName)))
        {
            return false;
        }

        var database = Quote(master.DatabaseName);
        var owner = master.OwnerName ?? throw new InvalidOperationException(
            $"The master database {master.DatabaseName} does not exist and ConnectionStrings:Database names no account to own it: create it (CREATE DATABASE {database} OWNER <the owner's account>) and start again.");
        var superuserStatement = $"CREATE DATABASE {database} OWNER {Quote(owner)}";
        if (!await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @owner)", cancellationToken, ("owner", owner)))
        {
            throw new InvalidOperationException(
                $"The master database {master.DatabaseName} does not exist, nor does its owner's account {owner} (ConnectionStrings:Database): create the account first (docs/DEPLOYMENT.md), then start again.");
        }

        if (await ExecuteScalarAsync<bool>(connection, "SELECT current_user = @owner::name OR pg_has_role(current_user, @owner::name, 'SET')", cancellationToken, ("owner", owner)))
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

            return true;
        }

        try
        {
            await ExecuteAsync(connection, $"GRANT {Quote(owner)} TO CURRENT_USER WITH INHERIT FALSE, SET TRUE", cancellationToken);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            throw new InvalidOperationException(
                $"The master database {master.DatabaseName} does not exist, and the administration account may not create it for {owner} (it holds no ADMIN OPTION on that role: a role it did not create). Let a superuser run: {superuserStatement}; then start again (docs/DEPLOYMENT.md).",
                refused);
        }

        try
        {
            await ExecuteAsync(connection, superuserStatement, cancellationToken);
        }
        finally
        {
            // Only the membership this account granted itself goes; one another role granted stays.
            await ExecuteAsync(connection, $"REVOKE {Quote(owner)} FROM CURRENT_USER", CancellationToken.None);
        }

        return true;
    }

    /// <summary>
    /// Sets the privileges of the master database's application role, as the owner inside the master (after its
    /// migration, at every start and before an operator's command): it connects, uses the schema, reads and writes the
    /// data of the tables of the master's model and every sequence, only reads and adds entries of the platform's audit
    /// trail, keys of the Data Protection key ring and the platform's secrets, only reads the migrations' history and has
    /// nothing of any other table (the log; <see cref="MasterAccessOf"/>); no <c>CREATE</c> on the schema. The grants
    /// follow the model at every start, so no default privileges are left: a table the owner creates later — the log's,
    /// which the sink may create at any time (review R2-X01) — gives the role nothing until a start that knows it.
    /// Refused (the start stops): an application role that is the owner or a member of the owner's role or of the role
    /// owning <c>audit_entries</c> (the trigger <c>audit_entries_append_only</c> would let it delete), one that still holds
    /// what it must not after the revocation (a grant to <c>PUBLIC</c>, a membership of <c>pg_write_all_data</c> or
    /// <c>pg_read_all_data</c>, a grant on a table of another owner), and one that may not connect or use the schema when
    /// the owner may not grant it (the owner does not own the database or the schema; <c>PUBLIC</c>'s rights are left as
    /// they are). The grants, the revocations and their check are one transaction, so another server's requests never see
    /// the trail writable.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task GrantMasterAsync(MasterDatabase master, CancellationToken cancellationToken)
        => GrantMasterAsync(master, onlyKnownTables: false, cancellationToken);

    /// <summary>
    /// Sets the privileges of the master database's application role (<see cref="GrantMasterAsync(MasterDatabase, CancellationToken)"/>).
    /// The start applies the whole rule; an operator's command (review R2-Y04 = R5-Y02), which may run beside servers of
    /// another version and before the master is migrated to its own, only grants what its model needs: a table its model
    /// does not know — one a newer version added and its servers use, or one this version dropped and older servers still
    /// use — keeps whatever the role holds there, with no revocation, no default privileges revoked and no check of it.
    /// </summary>
    /// <param name="master">The master database's accounts.</param>
    /// <param name="onlyKnownTables">Whether to leave the tables outside the model (and the default privileges) alone: the
    /// operator's repair.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task GrantMasterAsync(MasterDatabase master, bool onlyKnownTables, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (!master.SeparateRole)
        {
            return;
        }

        var role = master.ApplicationRole;
        var app = Quote(role);
        var appParameter = ("app", (object)role);
        IReadOnlySet<string> model;
        await using (var context = master.OwnerContext(databases.MigrationTimeout))
        {
            model = context.Model.GetRelationalModel().Tables
                .Where(static t => t.Schema is null or "public")
                .Select(static t => t.Name)
                .ToHashSet(StringComparer.Ordinal);
        }

        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString)
        {
            Pooling = false,
            CommandTimeout = (int)databases.MigrationTimeout.TotalSeconds,
        }.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        const string Owning = "SELECT current_user = @app::name OR pg_has_role(@app::name, current_user, 'MEMBER') OR coalesce((SELECT pg_has_role(@app::name, relowner, 'MEMBER') FROM pg_class WHERE oid = to_regclass('audit_entries')), false)";
        if (await ExecuteScalarAsync<bool>(connection, Owning, cancellationToken, appParameter))
        {
            throw new InvalidOperationException(
                $"The master database's application role {role} is its owner's account or a member of the owner's role (or of the role that owns audit_entries): it could delete the platform's audit trail. Revoke that membership (REVOKE <owner> FROM \"{role}\") or name another owner in ConnectionStrings:Database, then start again.");
        }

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

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Every table of the schema (the master's are there once it is migrated: an operator's command may come first).
        // A table of another owner (a log another account of ConnectionStrings:Logs created) is left as it is: a REVOKE
        // without any privilege of it would fail; the check below still finds what the role holds there.
        var statements = new StringBuilder(onlyKnownTables
            ? string.Empty
            : $"""
            ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON TABLES FROM {app};
            ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON SEQUENCES FROM {app};

            """);
        statements.Append(CultureInfo.InvariantCulture, $"GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO {app};\n");
        foreach (var table in await ReadMasterTablesAsync(connection, appParameter, cancellationToken))
        {
            var access = MasterAccessOf(table.Name, model);
            if (!table.Owned || (onlyKnownTables && access == MasterTableAccess.None))
            {
                continue;
            }

            statements.Append(CultureInfo.InvariantCulture, $"REVOKE ALL ON TABLE {Quote(table.Name)} FROM {app};\n");
            if (PrivilegesOf(access) is { } privileges)
            {
                statements.Append(CultureInfo.InvariantCulture, $"GRANT {privileges} ON TABLE {Quote(table.Name)} TO {app};\n");
            }
        }

        await ExecuteAsync(connection, statements.ToString(), cancellationToken);

        // What it must not hold, read back in the same transaction (through PUBLIC or a role it belongs to it may still).
        foreach (var table in await ReadMasterTablesAsync(connection, appParameter, cancellationToken))
        {
            var access = MasterAccessOf(table.Name, model);
            if (onlyKnownTables && access == MasterTableAccess.None)
            {
                // Not this version's table: the start of the version that knows it decides (review R2-Y04).
                continue;
            }

            if (ExcessOf(access, table) is { } excess)
            {
                throw new InvalidOperationException(
                    $"The master database's application role {role} may still {excess} the table {table.Name} after the revocation (a grant to PUBLIC or to a role it belongs to, such as pg_write_all_data or pg_read_all_data, or a grant of the table's owner when that is not the account of ConnectionStrings:Database): revoke it, then start again.");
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
                .EnableRetryOnFailure(maxRetryCount: 3)
                .CommandTimeout((int)databases.MigrationTimeout.TotalSeconds))
            .UseSnakeCaseNamingConvention()
            .Options);
    }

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
    /// Whether the organization's database has roles of its own.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The result.</returns>
    private static bool Separate(Organization organization) => organization.OwnerPassword is not null && organization.AppPassword is not null;

    /// <summary>
    /// Drops a database if it exists, after ending the sessions the administration account may end there (the
    /// organization's roles, whose member it is, and its own).
    /// </summary>
    /// <remarks>
    /// Not <c>WITH (FORCE)</c>: a non-superuser's forced drop must signal every backend of the database and fails
    /// (42501 "permission denied to terminate process") on one it may not signal — an autovacuum worker, which the
    /// server runs as no role a non-superuser holds, cleaning a database just migrated or restored. A plain drop has the
    /// server stop its autovacuum workers itself and wait up to five seconds for the ended sessions to go; a session of
    /// another role (an operator's psql) still makes it fail, as it should.
    /// </remarks>
    /// <param name="connection">The administration account's connection.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task DropDatabaseAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, EndSessions, cancellationToken, ("databases", new[] { database }));
        await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {Quote(database)}", cancellationToken);
    }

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
        try
        {
            await ExecuteAsync(connection, grant, cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // Checked below.
        }

        if (!await ExecuteScalarAsync<bool>(connection, check, cancellationToken, ("app", role)))
        {
            throw new InvalidOperationException(refusal);
        }
    }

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
        MasterTableAccess.ReadAndAdd => "SELECT, INSERT",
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
    /// grants (the default privileges give the role every table the owner creates) and after every migration.
    /// </summary>
    /// <param name="connection">A connection inside the database (the administration account or the owner).</param>
    /// <param name="role">The application role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role still holds such a privilege (through <c>PUBLIC</c> or a
    /// role it belongs to).</exception>
    private static async Task RestrictOrganizationAppAsync(NpgsqlConnection connection, string role, CancellationToken cancellationToken)
    {
        var app = Quote(role);
        if (await ExecuteScalarAsync<bool>(connection, "SELECT to_regclass('audit_entries') IS NOT NULL", cancellationToken))
        {
            await ExecuteAsync(connection, $"REVOKE UPDATE, DELETE, TRUNCATE ON TABLE audit_entries FROM {app}", cancellationToken);
        }

        if (await ExecuteScalarAsync<bool>(connection, $"SELECT to_regclass('\"{MigrationsHistory}\"') IS NOT NULL", cancellationToken))
        {
            await ExecuteAsync(connection, $"REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE \"{MigrationsHistory}\" FROM {app}", cancellationToken);
        }

        const string Held = """
            SELECT coalesce(has_table_privilege(@app::name, to_regclass('audit_entries'), 'UPDATE')
                            OR has_table_privilege(@app::name, to_regclass('audit_entries'), 'DELETE')
                            OR has_table_privilege(@app::name, to_regclass('audit_entries'), 'TRUNCATE'), false)
                OR coalesce(has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'INSERT')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'UPDATE')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'DELETE')
                            OR has_table_privilege(@app::name, to_regclass('"__EFMigrationsHistory"'), 'TRUNCATE'), false)
            """;
        if (await ExecuteScalarAsync<bool>(connection, Held, cancellationToken, ("app", role)))
        {
            throw new InvalidOperationException(
                $"The application role {role} may still update, delete or truncate audit_entries or write the migrations' history of its database after the revocation (a grant to PUBLIC or to a role it belongs to, such as pg_write_all_data): revoke it, then start again.");
        }
    }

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
            await AsAdministratorOfAsync(connection, role, () => ExecuteAsync(connection, $"GRANT {Quote(role)} TO CURRENT_USER", cancellationToken));
        }
    }

    /// <summary>
    /// Runs a change of a role that needs the administration account to administer it. Since PostgreSQL 16
    /// <c>CREATEROLE</c> covers only the roles an account created itself: after a move to another administration account
    /// (<c>ConnectionStrings:Administration</c>) — or the first one, where the master's owner created the roles before —
    /// the roles the previous one created are refused with a message that names the statement the operator runs and
    /// every role it is needed for (reviews R5-N07, R5-X05; docs/DEPLOYMENT.md).
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="role">The role.</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private static async Task AsAdministratorOfAsync(NpgsqlConnection connection, string role, Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            var administrator = new NpgsqlConnectionStringBuilder(connection.ConnectionString).Username;
            throw new InvalidOperationException(
                $"The administration account {administrator} may not administer the role {role}: since PostgreSQL 16 CREATEROLE covers only the roles an account created itself, "
                + "and this one was created by another account (a former administration account, or the master's owner while ConnectionStrings:Administration was not set). "
                + $"Let the account that created it (or a superuser) run GRANT \"{role}\" TO \"{administrator}\" WITH ADMIN OPTION, and the same for every other role it created "
                + "(each organization's <database>_owner and <database>_app, the master's <master>_app), then start again (docs/DEPLOYMENT.md, docs/ORGANIZATION-DATABASES.md).",
                exception);
        }
    }

    /// <summary>
    /// The statements that let only the organization's roles connect to one of its databases.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <returns>The statements.</returns>
    private static string ConnectPrivileges(Organization organization, string database)
        => $"REVOKE ALL ON DATABASE {Quote(database)} FROM PUBLIC; GRANT CONNECT, TEMPORARY ON DATABASE {Quote(database)} TO {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))}; GRANT CONNECT ON DATABASE {Quote(database)} TO {Quote(OrganizationDatabases.AppRole(organization.DatabaseName))}";

    /// <summary>
    /// Creates a database of the organization (owned by its owner role when it has one) with its connection privileges.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task CreateDatabaseAsync(NpgsqlConnection connection, Organization organization, string database, CancellationToken cancellationToken)
    {
        var separate = Separate(organization);
        await ExecuteAsync(
            connection,
            separate ? $"CREATE DATABASE {Quote(database)} OWNER {Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName))}" : $"CREATE DATABASE {Quote(database)}",
            cancellationToken);
        if (separate)
        {
            await ExecuteAsync(connection, ConnectPrivileges(organization, database), cancellationToken);
        }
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
        var separate = Separate(organization);

        await using (var connection = await OpenAsync(null, cancellationToken))
        {
            if (separate)
            {
                await EnsureRoleAsync(connection, OrganizationDatabases.OwnerRole(database), secrets.UnprotectPassword(organization.Id, organization.OwnerPassword!), true, OwnerConnectionLimit, database, cancellationToken);
                await EnsureRoleAsync(connection, OrganizationDatabases.AppRole(database), secrets.UnprotectPassword(organization.Id, organization.AppPassword!), organization.State != OrganizationState.Suspended, databases.AppConnectionLimit, database, cancellationToken);
                await AddAdministrationToRoleAsync(connection, OrganizationDatabases.OwnerRole(database), cancellationToken);
                await AddAdministrationToRoleAsync(connection, OrganizationDatabases.AppRole(database), cancellationToken);
            }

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
    /// requests never see the history or the trail writable in between.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task GrantAsync(Organization organization, string database, CancellationToken cancellationToken)
    {
        var owner = Quote(OrganizationDatabases.OwnerRole(organization.DatabaseName));
        var app = Quote(OrganizationDatabases.AppRole(organization.DatabaseName));
        await using var inside = await OpenAsync(database, cancellationToken);
        await using var transaction = await inside.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(
            inside,
            $"""
            REVOKE ALL ON SCHEMA public FROM PUBLIC;
            GRANT USAGE, CREATE ON SCHEMA public TO {owner};
            GRANT USAGE ON SCHEMA public TO {app};
            ALTER DEFAULT PRIVILEGES FOR ROLE {owner} IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {app};
            ALTER DEFAULT PRIVILEGES FOR ROLE {owner} IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO {app};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {app};
            GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO {app};
            """,
            cancellationToken);
        await RestrictOrganizationAppAsync(inside, OrganizationDatabases.AppRole(organization.DatabaseName), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Creates a role or sets its attributes (<see cref="RoleStatement"/>); the password is set (as its SCRAM-SHA-256
    /// verifier, so the password itself never appears in a command or the server's statement log) only for a new role or
    /// when the stored one no longer signs in — not at every start. An existing role with privileges an organization's
    /// role must not hold is refused.
    /// </summary>
    /// <param name="connection">The administration connection.</param>
    /// <param name="role">The role.</param>
    /// <param name="password">Its password.</param>
    /// <param name="login">Whether it may sign in.</param>
    /// <param name="connectionLimit">The most connections.</param>
    /// <param name="database">The organization's database (where the role signs in).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task EnsureRoleAsync(NpgsqlConnection connection, string role, string password, bool login, int connectionLimit, string database, CancellationToken cancellationToken)
    {
        var exists = await ExecuteScalarAsync<bool>(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role)", cancellationToken, ("role", role));
        if (exists && await ExecuteScalarAsync<bool>(connection, $"SELECT {ForbiddenAttributes} FROM pg_roles WHERE rolname = @role", cancellationToken, ("role", role)))
        {
            throw new InvalidOperationException($"The role {role} holds SUPERUSER, CREATEDB, CREATEROLE, REPLICATION or BYPASSRLS. A role of the cabinet's databases (an organization's, the master's application role) must not: a superuser has to remove them.");
        }

        var renew = !exists || !await CanSignInAsync(role, password, database, cancellationToken);
        await AsAdministratorOfAsync(connection, role, () => ExecuteAsync(connection, RoleStatement(role, exists, login, connectionLimit, renew ? ScramVerifier.Of(password) : null), cancellationToken));
    }

    /// <summary>
    /// Whether a role signs in to a database with a password (a missing database, a locked role or a refused password
    /// all answer no).
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="password">The password.</param>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> CanSignInAsync(string role, string password, string database, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(databases.AdministrationConnectionString(database)) { Username = role, Password = password, Timeout = 5 };
        try
        {
            await using var attempt = new NpgsqlConnection(builder.ConnectionString);
            await attempt.OpenAsync(cancellationToken);
            return true;
        }
        catch (NpgsqlException)
        {
            return false;
        }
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
