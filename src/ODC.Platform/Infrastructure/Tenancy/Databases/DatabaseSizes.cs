using Npgsql;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The size of an organization's database for the platform administrator's card of the organization. PostgreSQL tells
/// the size of a database only to a role that may connect to it (or holds <c>pg_read_all_stats</c>), and the master's
/// application role may connect to the master alone (review R5-Q05), so the size is read in that database as its owner
/// (whose role connects there, also while the organization is suspended), with one fixed statement.
/// </summary>
/// <param name="databases">Where the organizations' databases are.</param>
public sealed class DatabaseSizes(OrganizationDatabases databases)
{
    /// <summary>
    /// The size of the organization's database.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its size in bytes.</returns>
    /// <exception cref="NpgsqlException">The database cannot be reached (missing, down).</exception>
    public async Task<long> OfAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)) { Timeout = 5 }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT pg_database_size(current_database())", connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
