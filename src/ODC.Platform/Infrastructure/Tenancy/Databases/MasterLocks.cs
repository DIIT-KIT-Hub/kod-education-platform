using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Named PostgreSQL advisory locks of the master database, each held on a connection of its own (no pool) until it is
/// disposed — also when the work fails or the process ends —, so several servers and the operator's commands take turns
/// on one organization's creation, deletion or audit archives.
/// </summary>
internal static class MasterLocks
{
    /// <summary>
    /// The name of the lock of an organization's creation.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The name.</returns>
    public static string CreationOf(Guid organization) => $"odc.organization-creation:{organization:N}";

    /// <summary>
    /// The name of the lock of an organization's deletion.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The name.</returns>
    public static string DeletionOf(Guid organization) => $"odc.organization-deletion:{organization:N}";

    /// <summary>
    /// The name of the lock of a trail's archives: the operator's <c>audit-archive</c> and the deletion of the
    /// organization (which exports the trail and gives the earlier archives to the platform) never interleave (review
    /// R5-V04).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <returns>The name.</returns>
    public static string ArchivesOf(Guid? organization) => organization is { } id ? $"odc.audit-archive:{id:N}" : "odc.audit-archive:platform";

    /// <summary>
    /// Takes a lock.
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection.</param>
    /// <param name="key">The name of the lock.</param>
    /// <param name="wait">Whether to wait while another one holds it (only the cancellation ends the wait).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection holding the lock, or <see langword="null"/> when another one holds it.</returns>
    public static async Task<NpgsqlConnection?> TakeAsync(string masterConnectionString, string key, bool wait, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(masterConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);

            // pg_advisory_lock returns void (it returns once the lock is held), pg_try_advisory_lock whether it took it.
            await using var command = new NpgsqlCommand(
                wait ? "SELECT pg_advisory_lock(hashtextextended(@key, 0))" : "SELECT pg_try_advisory_lock(hashtextextended(@key, 0))",
                connection);
            command.CommandTimeout = wait ? 0 : command.CommandTimeout;
            command.Parameters.AddWithValue("key", key);
            if (wait)
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
                return connection;
            }

            if (await command.ExecuteScalarAsync(cancellationToken) is true)
            {
                return connection;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }
}
