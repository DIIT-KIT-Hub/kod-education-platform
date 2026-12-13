using System.Globalization;
using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Named PostgreSQL advisory locks of the master database, each held on a connection of its own (no pool) until it is
/// disposed — also when the work fails or the process ends —, so several servers, the requests of the administration and
/// the operator's commands take turns on one organization's life or audit archives.
/// </summary>
internal static class MasterLocks
{
    /// <summary>
    /// The name of the lock of the suspensions: the rule that the last active organization is never suspended is
    /// decided by one suspension at a time (review R5-08), or two suspensions of the last two would both pass it.
    /// </summary>
    public const string Suspensions = "odc.organization-suspensions";

    /// <summary>
    /// The name of the lock of an organization's life (review R5-08): its creation, suspension, resumption, deletion,
    /// the rotation of its passwords, its backup and restore — requests, the background work, the start's preparation and
    /// the operator's commands alike — take it and read the organization again under it, so a restore never races a
    /// deletion and a backup never meets a rotation of the passwords it signs in with.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The name.</returns>
    public static string LifecycleOf(Guid organization) => $"odc.organization-lifecycle:{organization:N}";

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
    public static Task<NpgsqlConnection?> TakeAsync(string masterConnectionString, string key, bool wait, CancellationToken cancellationToken)
        => TakeAsync(masterConnectionString, key, wait ? Timeout.InfiniteTimeSpan : TimeSpan.Zero, cancellationToken);

    /// <summary>
    /// Takes a lock, waiting at most a while for another holder (a request of the administration must not hang behind an
    /// operator's backup of an hour: <c>lock_timeout</c> of its session ends the wait).
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection.</param>
    /// <param name="key">The name of the lock.</param>
    /// <param name="wait">How long to wait: <see cref="TimeSpan.Zero"/> not at all, <see cref="Timeout.InfiniteTimeSpan"/>
    /// until it is free (only the cancellation ends the wait).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection holding the lock, or <see langword="null"/> when another one held it all the while.</returns>
    public static async Task<NpgsqlConnection?> TakeAsync(string masterConnectionString, string key, TimeSpan wait, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(masterConnectionString) { Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            if (wait == TimeSpan.Zero)
            {
                // pg_try_advisory_lock returns whether it took it.
                await using var attempt = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@key, 0))", connection);
                attempt.Parameters.AddWithValue("key", key);
                if (await attempt.ExecuteScalarAsync(cancellationToken) is true)
                {
                    return connection;
                }
            }
            else
            {
                if (wait != Timeout.InfiniteTimeSpan)
                {
                    await using var limit = new NpgsqlCommand("SELECT set_config('lock_timeout', @limit, false)", connection);
                    limit.Parameters.AddWithValue("limit", Math.Max(1L, (long)Math.Ceiling(wait.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture));
                    await limit.ExecuteNonQueryAsync(cancellationToken);
                }

                // pg_advisory_lock returns void: it returns once the lock is held, or fails when lock_timeout ends the wait.
                await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@key, 0))", connection) { CommandTimeout = 0 };
                command.Parameters.AddWithValue("key", key);
                try
                {
                    await command.ExecuteNonQueryAsync(cancellationToken);
                    return connection;
                }
                catch (PostgresException timeout) when (timeout.SqlState == PostgresErrorCodes.LockNotAvailable)
                {
                    // Another one held it all the while.
                }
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
