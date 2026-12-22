using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The two accounts of the master database (review R5-Q05), like an organization's two roles: the owner
/// (<c>ConnectionStrings:Database</c>) owns its tables and runs its migrations, the start's lock and grants, the
/// operator's archive of the platform's audit trail and the log; the application role <c>&lt;master&gt;_app</c> serves
/// every request and background service (<see cref="MasterDbContext"/>) with data only — no DDL, and the platform's trail
/// only read and added to, so a compromised request path (an injected query, a bug) cannot erase it: the trigger
/// <c>audit_entries_append_only</c> lets a deletion through only for a member of the table owner's role. The
/// application role's password is derived from the owner's (<see cref="ApplicationPasswordOf"/>): nothing is stored,
/// every server derives the same one, and it reveals nothing of the owner's. The start creates and repairs the role
/// (<see cref="OrganizationDatabaseAdmin.EnsureMasterRoleAsync(MasterDatabase, int, CancellationToken)"/>) before anything opens the application's connection.
/// Without <see cref="DatabaseOptions.SeparateRole"/>, without a password in the owner's connection string (integrated
/// security, a certificate, <c>.pgpass</c>) or without a database name in it, the requests run as the owner, as before.
/// </summary>
public sealed class MasterDatabase
{
    /// <summary>
    /// What the application role's password is derived for (with the database's name after it).
    /// </summary>
#pragma warning disable S2068 // No password: what one is derived for.
    private const string PasswordPurpose = "ODC master application role\n";
#pragma warning restore S2068

    /// <summary>
    /// Initializes a new instance of the <see cref="MasterDatabase"/> class.
    /// </summary>
    /// <param name="ownerConnectionString">The owner's connection string (<c>ConnectionStrings:Database</c>).</param>
    /// <param name="options">The pools and whether the master has an application role of its own.</param>
    public MasterDatabase(string ownerConnectionString, DatabaseOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerConnectionString);
        ArgumentNullException.ThrowIfNull(options);

        // The owner's text keeps the master's pool limit as before (review R5-Q02): the organizations' connection strings
        // and the administration fallback are derived from it (OrganizationDatabases).
        OwnerConnectionString = DatabaseOptions.Pooled(ownerConnectionString, options.MaxPoolSize);
        var owner = new NpgsqlConnectionStringBuilder(ownerConnectionString);
        DatabaseName = owner.Database ?? string.Empty;
        ApplicationRole = ApplicationRoleOf(DatabaseName);
        OwnerName = owner.Username;
        if (!options.SeparateRole)
        {
            SharedReason = "Database:SeparateRole is false";
        }
        else if (string.IsNullOrEmpty(owner.Password))
        {
            SharedReason = "ConnectionStrings:Database has no password (integrated security, a certificate or .pgpass)";
        }
        else if (DatabaseName.Length == 0)
        {
            SharedReason = "ConnectionStrings:Database names no database";
        }

        if (SharedReason is not null)
        {
            ApplicationConnectionString = OwnerConnectionString;
            return;
        }

        ApplicationPassword = ApplicationPasswordOf(owner.Password!, DatabaseName);
        ApplicationConnectionString = DatabaseOptions.Pooled(
            new NpgsqlConnectionStringBuilder(ownerConnectionString) { Username = ApplicationRole, Password = ApplicationPassword }.ConnectionString,
            options.MaxPoolSize);
    }

    /// <summary>
    /// Gets the owner's connection string (with the master's pool limit).
    /// </summary>
    public string OwnerConnectionString { get; }

    /// <summary>
    /// Gets the connection string the requests and background services use: the application role's, or the owner's
    /// without a role of its own.
    /// </summary>
    public string ApplicationConnectionString { get; }

    /// <summary>
    /// Gets the name of the master database (empty when the connection string names none).
    /// </summary>
    public string DatabaseName { get; }

    /// <summary>
    /// Gets the name of the application role (<c>&lt;master&gt;_app</c>).
    /// </summary>
    public string ApplicationRole { get; }

    /// <summary>
    /// Gets the owner's account as the connection string names it (null: Npgsql's default, the system's user).
    /// </summary>
    public string? OwnerName { get; }

    /// <summary>
    /// Gets why the requests run as the owner (null: the master has an application role of its own).
    /// </summary>
    public string? SharedReason { get; }

    /// <summary>
    /// Gets a value indicating whether the master is served by an application role of its own.
    /// </summary>
    public bool SeparateRole => SharedReason is null;

    /// <summary>
    /// Gets the application role's password (null without a role of its own).
    /// </summary>
    internal string? ApplicationPassword { get; }

    /// <summary>
    /// Reads the master's accounts from the configuration (<c>ConnectionStrings:Database</c>, section <c>Database</c>).
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The master's accounts.</returns>
    /// <exception cref="InvalidOperationException">No connection string of the master database.</exception>
    public static MasterDatabase Of(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new MasterDatabase(
            configuration.GetConnectionString("Database") ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Database' is not configured."),
            DatabaseOptions.Read(configuration));
    }

    /// <summary>
    /// The name of the master database's application role.
    /// </summary>
    /// <param name="database">The master database.</param>
    /// <returns>The role's name.</returns>
    public static string ApplicationRoleOf(string database) => database + "_app";

    /// <summary>
    /// The application role's password: HMAC-SHA256 keyed with the owner's password (UTF-8) over
    /// <c>"ODC master application role\n" + database</c>, base64url without padding (43 characters, 256 bits). The same
    /// owner's password and database always give the same one, so every server and the operator's commands derive it
    /// without storing it; a new owner's password gives a new one, which the next start sets.
    /// </summary>
    /// <param name="ownerPassword">The owner's password.</param>
    /// <param name="database">The master database.</param>
    /// <returns>The password.</returns>
    public static string ApplicationPasswordOf(string ownerPassword, string database)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerPassword);
        ArgumentException.ThrowIfNullOrEmpty(database);
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(ownerPassword), Encoding.UTF8.GetBytes(PasswordPurpose + database));
        return Base64Url.EncodeToString(mac);
    }

    /// <summary>
    /// Saves a context of the master as its owner instead of the application role (audit DB-01): the changes of the
    /// registry the application role may not make — an organization's passwords, its key, the decision to delete it, the
    /// removal of its row (<see cref="MasterTableAccess.Registry"/>). The same context saves, so its audit entries, the
    /// chain and the row versions work as in any other save; the connection has no pool and is closed with the save. A
    /// master without a role of its own just saves.
    /// </summary>
    /// <param name="context">The context (no transaction or connection of it is open).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task SaveAsOwnerAsync(MasterDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!SeparateRole)
        {
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A save as the master's owner needs a connection of its own: it cannot join an open transaction.");
        }

        var application = context.Database.GetConnectionString();
        context.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(OwnerConnectionString) { Pooling = false }.ConnectionString);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            context.Database.SetConnectionString(application);
        }
    }

    /// <summary>
    /// A context of the master opened as its owner, for the start's migration (the options of the registered context
    /// without its interceptors: a migration saves no entities; no pool: it is used once).
    /// </summary>
    /// <param name="commandTimeout">How long one command may run.</param>
    /// <returns>The context (the caller disposes it).</returns>
    internal MasterDbContext OwnerContext(TimeSpan commandTimeout)
        => new(new DbContextOptionsBuilder<MasterDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(OwnerConnectionString) { Pooling = false }.ConnectionString, npgsql => npgsql
                .MigrationsAssembly(ModelRules.MigrationsAssembly)
                .CommandTimeout((int)commandTimeout.TotalSeconds))
            .UseSnakeCaseNamingConvention()
            .Options);
}
