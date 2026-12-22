using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The size of an organization's database for the platform administrator's card of the organization. PostgreSQL tells
/// the size of a database only to a role that may connect to it (or holds <c>pg_read_all_stats</c>), and the master's
/// application role may connect to the master alone (review R5-Q05), so the size is read in that database with one fixed
/// statement: as the organization's application role while it is active — the connections its requests use anyway, the
/// owner's password staying out of a page anyone of the administration opens (review R4-X07) — and as its owner
/// otherwise, the only role that may sign in to the database of an organization that does not work.
/// </summary>
/// <param name="databases">Where the organizations' databases are.</param>
public sealed class DatabaseSizes(OrganizationDatabases databases)
{
    /// <summary>
    /// How long the database may take to answer: the card shows everything else without it.
    /// </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The size of the organization's database.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its size in bytes.</returns>
    /// <exception cref="NpgsqlException">The database cannot be reached (missing, down, too slow).</exception>
    public async Task<long> OfAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(Patience);
        try
        {
            await using var connection = new NpgsqlConnection(ConnectionStringOf(organization));
            await connection.OpenAsync(limited.Token);
            await using var command = new NpgsqlCommand("SELECT pg_database_size(current_database())", connection);
            return (long)(await command.ExecuteScalarAsync(limited.Token))!;
        }
        catch (OrganizationUnavailableException refused)
        {
            // The registry misses the passwords: the card still shows the organization.
            throw new NpgsqlException(refused.Message, refused);
        }
        catch (OperationCanceledException slow) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NpgsqlException($"The database {organization.DatabaseName} did not tell its size within {Patience.TotalSeconds:0} seconds.", slow);
        }
    }

    /// <summary>
    /// The connection the size is read with: the very text of the requests' connections of an active organization (their
    /// pool), else the owner's.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The connection string.</returns>
    internal string ConnectionStringOf(Organization organization)
        => organization.IsActive ? databases.ConnectionStringOf(organization) : databases.OwnerConnectionStringOf(organization);
}
