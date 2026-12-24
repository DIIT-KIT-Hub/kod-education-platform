using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Where the databases of organizations are and how they are opened: on the server of the master database, each under
/// its own name (<c>&lt;master&gt;_org_&lt;code&gt;</c>, fixed at creation) and, with
/// <see cref="OrganizationOptions.SeparateRoles"/>, with roles of its own: <c>&lt;database&gt;_app</c> for the requests
/// (data only) and <c>&lt;database&gt;_owner</c> for the migrations. Npgsql keeps one small pool per connection string
/// (<see cref="OrganizationOptions.MaxPoolSize"/>); the connection strings are built once per organization and password,
/// so a request decrypts nothing. Every one pins the schemas a bare name is looked up in
/// (<see cref="DatabaseOptions.SearchPath"/>, review R2-B01).
/// </summary>
/// <param name="masterConnectionString">The connection string of the master database.</param>
/// <param name="secrets">Decrypts the passwords of the roles.</param>
/// <param name="options">The settings.</param>
/// <param name="administrationConnectionString">The connection string of the account that creates and drops databases and
/// roles (<c>ConnectionStrings:Administration</c>; null: the master's account does it).</param>
public sealed class OrganizationDatabases(string masterConnectionString, OrganizationSecrets secrets, IOptions<OrganizationOptions> options, string? administrationConnectionString = null)
{
    /// <summary>
    /// The connection strings of the application roles, by organization and its encrypted password (a rotated password
    /// makes a new one).
    /// </summary>
    private readonly ConcurrentDictionary<(Guid Organization, string Database, string? Password), string> _connectionStrings = new();

    /// <summary>
    /// Gets the largest pool of one organization's database on this server.
    /// </summary>
    public int MaxPoolSize => options.Value.MaxPoolSize;

    /// <summary>
    /// Gets the connection limit of an organization's application role: the pools of every server and of one operator
    /// command, and two more (<see cref="OrganizationOptions.AppConnectionLimit"/>).
    /// </summary>
    public int AppConnectionLimit => options.Value.AppConnectionLimit();

    /// <summary>
    /// Gets a value indicating whether databases get roles of their own.
    /// </summary>
    public bool SeparateRoles => options.Value.SeparateRoles;

    /// <summary>
    /// Gets how many days pass between the decision to delete an organization and the deletion.
    /// </summary>
    public int DeletionGraceDays => options.Value.DeletionGraceDays;

    /// <summary>
    /// Gets how long one command of a migration may run.
    /// </summary>
    public TimeSpan MigrationTimeout => TimeSpan.FromSeconds(options.Value.MigrationTimeoutSeconds);

    /// <summary>
    /// Gets a value indicating whether databases and roles are administered with an account of their own (not the
    /// master's).
    /// </summary>
    public bool SeparateAdministration => !string.IsNullOrWhiteSpace(administrationConnectionString);

    /// <summary>
    /// Gets the name of the master database.
    /// </summary>
    public string MasterDatabase => new NpgsqlConnectionStringBuilder(masterConnectionString).Database ?? "odc";

    /// <summary>
    /// Gets the connection string of the master database as its owner (no pool), for the registry a drop or a rename of a
    /// database asks first.
    /// </summary>
    internal string MasterConnectionString => new NpgsqlConnectionStringBuilder(masterConnectionString) { Pooling = false, SearchPath = DatabaseOptions.SearchPath }.ConnectionString;

    /// <summary>
    /// The role that owns an organization's database.
    /// </summary>
    /// <param name="databaseName">The database.</param>
    /// <returns>The role name.</returns>
    public static string OwnerRole(string databaseName) => databaseName + "_owner";

    /// <summary>
    /// The role the application works with in an organization's database.
    /// </summary>
    /// <param name="databaseName">The database.</param>
    /// <returns>The role name.</returns>
    public static string AppRole(string databaseName) => databaseName + "_app";

    /// <summary>
    /// Whether a database is one of an organization of this cabinet by its name (<c>&lt;master&gt;_org_…</c>,
    /// <see cref="NameFor"/>; the ones a restore works with too). Only such a database is ever dropped (audit DB-01): a
    /// registry row that names the master itself or another application's database deletes nothing. A cabinet whose master
    /// was renamed keeps its old organizations' databases but never drops them: rename them alike first.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <returns>The result.</returns>
    public bool IsOrganizationDatabase(string database)
    {
        ArgumentNullException.ThrowIfNull(database);
        var prefix = MasterDatabase + "_org_";
        return database.Length > prefix.Length && database.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether an organization's database is served by roles of its own. The registry must hold both passwords then;
    /// neither may be missing unless the settings say that this very database has no roles
    /// (<see cref="OrganizationOptions.SeparateRoles"/> off, or its name in
    /// <see cref="OrganizationOptions.DatabasesWithoutRoles"/>). Anything else is refused (audit DB-01): a statement that
    /// empties the passwords must not turn the requests of an organization into requests of the master's owner.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns><see langword="true"/> for roles of its own, <see langword="false"/> for the master's owner.</returns>
    /// <exception cref="OrganizationUnavailableException">The registry misses a password it must hold.</exception>
    public bool HasRoles(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (organization.OwnerPassword is not null && organization.AppPassword is not null)
        {
            return true;
        }

        if (organization.OwnerPassword is null && organization.AppPassword is null
            && (!SeparateRoles || options.Value.DatabasesWithoutRoles.Contains(organization.DatabaseName, StringComparer.Ordinal)))
        {
            return false;
        }

        throw new OrganizationUnavailableException(
            $"The registry holds no password of the roles of the database {organization.DatabaseName} (organization {organization.Code}), and it is never opened as the master's owner instead. "
            + "If the row was changed, restore owner_password and app_password from a backup of the master database. "
            + "If the organization was created while Organizations:SeparateRoles was false, name its database in Organizations:DatabasesWithoutRoles (docs/ORGANIZATION-DATABASES.md).");
    }

    /// <summary>
    /// Gets the connection string of an organization's database for the requests (the application role).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The connection string.</returns>
    /// <exception cref="OrganizationUnavailableException">The registry misses the passwords (<see cref="HasRoles"/>).</exception>
    public string ConnectionStringOf(Organization organization)
    {
        var separate = HasRoles(organization);
        return _connectionStrings.GetOrAdd((organization.Id, organization.DatabaseName, organization.AppPassword), _ =>
        {
            var builder = new NpgsqlConnectionStringBuilder(masterConnectionString)
            {
                Database = organization.DatabaseName,
                MaxPoolSize = MaxPoolSize,
                ConnectionIdleLifetime = 60,
                SearchPath = DatabaseOptions.SearchPath,
            };
            builder.ApplicationName = DatabaseOptions.NameOf(builder.ApplicationName, DatabaseOptions.OrganizationSuffix);
            if (separate)
            {
                builder.Username = AppRole(organization.DatabaseName);
                builder.Password = secrets.UnprotectPassword(organization.Id, organization.AppPassword!);
            }

            return builder.ConnectionString;
        });
    }

    /// <summary>
    /// Empties this process's pools of an organization's database (a suspension, a restore, a deletion): the pool of
    /// every connection string <see cref="ConnectionStringOf"/> built for it — each password it had here, a rotated one
    /// included —, and nothing else (review R5-10: <c>NpgsqlConnection.ClearAllPools</c> closed the master's, the log's
    /// and every other organization's connections too). The owner's and the administration account's connections have no
    /// pool.
    /// </summary>
    /// <param name="organization">The organization.</param>
    public void ClearPoolsOf(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        foreach (var (key, connectionString) in _connectionStrings)
        {
            if (key.Organization == organization.Id)
            {
                using var connection = new NpgsqlConnection(connectionString);
                NpgsqlConnection.ClearPool(connection);
            }
        }
    }

    /// <summary>
    /// Gets the connection string of an organization's database for its migrations and backups (the owner role; no pool).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The connection string.</returns>
    /// <exception cref="OrganizationUnavailableException">The registry misses the passwords (<see cref="HasRoles"/>).</exception>
    public string OwnerConnectionStringOf(Organization organization)
    {
        var separate = HasRoles(organization);
        var builder = new NpgsqlConnectionStringBuilder(masterConnectionString)
        {
            Database = organization.DatabaseName,
            Pooling = false,
            SearchPath = DatabaseOptions.SearchPath,
        };
        if (separate)
        {
            builder.Username = OwnerRole(organization.DatabaseName);
            builder.Password = secrets.UnprotectPassword(organization.Id, organization.OwnerPassword!);
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Gets a connection string with the account that creates and drops databases and roles
    /// (<c>ConnectionStrings:Administration</c>, else the master's).
    /// </summary>
    /// <param name="database">The database to connect to (null: the one the administration connection names, else the
    /// master database).</param>
    /// <returns>The connection string.</returns>
    public string AdministrationConnectionString(string? database = null)
    {
        if (SeparateAdministration)
        {
            var own = new NpgsqlConnectionStringBuilder(administrationConnectionString) { Pooling = false, SearchPath = DatabaseOptions.SearchPath };
            own.Database = database ?? own.Database ?? MasterDatabase;
            return own.ConnectionString;
        }

        return new NpgsqlConnectionStringBuilder(masterConnectionString) { Database = database ?? MasterDatabase, Pooling = false, SearchPath = DatabaseOptions.SearchPath }.ConnectionString;
    }

    /// <summary>
    /// Chooses the database name of a new organization: the master's name, <c>_org_</c> and the code in lower case
    /// (latin letters, digits and underscores), short enough for the names of its roles. Two codes may give one name
    /// (<c>A-B</c> and <c>A_B</c>): the registration refuses the second. None gives a name with a <c>$</c>, which marks the
    /// databases a restore works with (<see cref="OrganizationDatabaseAdmin.RestoreSuffix"/>).
    /// </summary>
    /// <param name="code">The organization's code.</param>
    /// <returns>The database name.</returns>
    public string NameFor(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var slug = new StringBuilder();
        foreach (var c in code.ToLowerInvariant())
        {
            slug.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? c : '_');
        }

        var name = string.Create(CultureInfo.InvariantCulture, $"{MasterDatabase}_org_{slug}");
        return name.Length <= Organization.DatabaseNameMaxLength ? name : name[..Organization.DatabaseNameMaxLength];
    }
}
