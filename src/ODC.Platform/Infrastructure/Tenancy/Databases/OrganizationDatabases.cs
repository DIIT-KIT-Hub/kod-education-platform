using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Where the databases of organizations are and how they are opened: on the server of the master database, each under
/// its own name (<c>&lt;master&gt;_org_&lt;code&gt;</c>, fixed at creation) and, with
/// <see cref="OrganizationOptions.SeparateRoles"/>, with roles of its own: <c>&lt;database&gt;_app</c> for the requests
/// (data only) and <c>&lt;database&gt;_owner</c> for the migrations. Npgsql keeps one small pool per connection string
/// (<see cref="OrganizationOptions.MaxPoolSize"/>); the connection strings are built once per organization and password,
/// so a request decrypts nothing.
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
    /// Gets the connection string of an organization's database for the requests (the application role).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The connection string.</returns>
    public string ConnectionStringOf(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return _connectionStrings.GetOrAdd((organization.Id, organization.DatabaseName, organization.AppPassword), _ =>
        {
            var builder = new NpgsqlConnectionStringBuilder(masterConnectionString)
            {
                Database = organization.DatabaseName,
                MaxPoolSize = MaxPoolSize,
                ConnectionIdleLifetime = 60,
            };
            if (string.IsNullOrEmpty(builder.ApplicationName))
            {
                builder.ApplicationName = DatabaseOptions.ApplicationName;
            }

            if (organization.AppPassword is { } password)
            {
                builder.Username = AppRole(organization.DatabaseName);
                builder.Password = secrets.UnprotectPassword(organization.Id, password);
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
    public string OwnerConnectionStringOf(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var builder = new NpgsqlConnectionStringBuilder(masterConnectionString)
        {
            Database = organization.DatabaseName,
            Pooling = false,
        };
        if (organization.OwnerPassword is { } password)
        {
            builder.Username = OwnerRole(organization.DatabaseName);
            builder.Password = secrets.UnprotectPassword(organization.Id, password);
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
            var own = new NpgsqlConnectionStringBuilder(administrationConnectionString) { Pooling = false };
            own.Database = database ?? own.Database ?? MasterDatabase;
            return own.ConnectionString;
        }

        return new NpgsqlConnectionStringBuilder(masterConnectionString) { Database = database ?? MasterDatabase, Pooling = false }.ConnectionString;
    }

    /// <summary>
    /// Chooses the database name of a new organization: the master's name, <c>_org_</c> and the code in lower case
    /// (latin letters, digits and underscores), short enough for the names of its roles.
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
