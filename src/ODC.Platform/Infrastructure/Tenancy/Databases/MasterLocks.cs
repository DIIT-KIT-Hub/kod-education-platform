using System.Globalization;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Seeding;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Named PostgreSQL advisory locks of the master database, each held on a connection of its own (no pool) until it is
/// disposed — also when the work fails or the process ends —, so several servers, the requests of the administration and
/// the operator's commands take turns on the start, one organization's life or its audit archives. A lock lives as long as
/// its session: both ends keep it alive (TCP keepalive: review R5-Z02; no idle timeouts: R5-W02), and the holder asks
/// <see cref="MasterLock.EnsureHeldAsync"/> before every step that cannot be undone, so a session that ended anyway
/// (terminated, cut by a firewall or a pooler) stops the work instead of letting another holder in unnoticed.
/// </summary>
internal static class MasterLocks
{
    /// <summary>
    /// The name of the lock of everything that could leave the platform without an administrator (audit findings TEN-03,
    /// TEN-04; <see cref="Authorization.PlatformAdministrators"/>): changes of people's positions and permissions, of
    /// accounts, of roles and the suspensions of organizations are decided one at a time, or two of them would both rely on
    /// the administrator the other one takes away. It also decides that the last active organization is never suspended
    /// (review R5-08). Taken after the lifecycle lock of an organization, never before one.
    /// </summary>
    public const string PlatformAdministrators = "odc.platform-administrators";

    /// <summary>
    /// The name of the start's lock: one start at a time creates roles, migrates and seeds, and an operator's command
    /// that changes the master's role or the platform's key waits for it (reviews R4-X03, R5-Y01). Always taken in the
    /// master database itself: advisory locks belong to one database, so a first start that held its lock in
    /// <c>postgres</c> kept nobody out of the master (review R5-Z03).
    /// </summary>
    public const string Start = "odc.start";

    /// <summary>
    /// The name of the lock of a change of the key of the platform's files (audit finding DB-12): one at a time. An
    /// organization's key is changed under its lifecycle lock.
    /// </summary>
    public const string PlatformFiles = "odc.platform-files";

    /// <summary>
    /// The name of the lock of the backups the servers make themselves (<see cref="Backups.BackupService"/>): one server at a
    /// time works on the schedule and the queue. Taken before the locks of what is backed up, by nobody else.
    /// </summary>
    public const string BackupWork = "odc.backups";

    /// <summary>
    /// The seconds a lock's session may stay silent before the system (and, between two commands, Npgsql) probes it, and
    /// the seconds between the probes (reviews R5-W02, R5-Z02): a firewall or NAT that forgets an idle connection sees
    /// traffic, and a peer that is gone is noticed.
    /// </summary>
    public const int KeepAliveSeconds = 30;

    /// <summary>
    /// The settings of a lock's session: no timeouts of idling, of a statement, of a wait for a lock or of a transaction,
    /// whatever the role or the server sets (the application role has its own:
    /// <see cref="OrganizationDatabaseAdmin.ApplicationRoleSettings"/>, and a wait for a lock is one statement), and the
    /// server's own TCP keepalive (<c>@keepalive</c> seconds; a Unix domain socket ignores it).
    /// </summary>
    private const string Settings = """
        SELECT set_config('idle_session_timeout', '0', false), set_config('idle_in_transaction_session_timeout', '0', false),
               set_config('statement_timeout', '0', false), set_config('lock_timeout', '0', false),
               set_config('transaction_timeout', '0', false),
               set_config('tcp_keepalives_idle', @keepalive, false), set_config('tcp_keepalives_interval', @keepalive, false)
        """;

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
    /// <returns>The lock, or <see langword="null"/> when another one holds it.</returns>
    public static Task<MasterLock?> TakeAsync(string masterConnectionString, string key, bool wait, CancellationToken cancellationToken)
        => TakeAsync(masterConnectionString, key, wait ? Timeout.InfiniteTimeSpan : TimeSpan.Zero, cancellationToken);

    /// <summary>
    /// The connection string of a lock's session (reviews R5-W02, R5-Z02): no pool (closing it releases the lock) and two
    /// kinds of keepalive, so a firewall, a NAT or a pooler in between does not drop the session that holds the lock.
    /// Npgsql's own <c>Keepalive</c> sends a message only between two commands — not while the session waits in
    /// <c>pg_advisory_lock</c> for another holder, which may take hours —, so the system's TCP keepalive
    /// (<c>TCP Keepalive</c> with its time and interval; Windows and Linux alike) covers that too. A Unix domain socket has
    /// no TCP options (setting them fails) and nothing between its ends that could forget it. The session asks nothing but
    /// PostgreSQL's own functions, so it looks names up in <c>pg_catalog</c> alone: the start takes its lock before it has
    /// checked what else stands in the database (review R2-B01).
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection.</param>
    /// <returns>The connection string.</returns>
    public static string SessionOf(string masterConnectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(masterConnectionString) { Pooling = false, KeepAlive = KeepAliveSeconds, ApplicationName = DatabaseOptions.LockApplicationName, SearchPath = DatabaseOptions.CatalogSearchPath };
        if (!IsUnixSocket(builder.Host))
        {
            builder.TcpKeepAlive = true;
            builder.TcpKeepAliveTime = KeepAliveSeconds;
            builder.TcpKeepAliveInterval = KeepAliveSeconds;
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// Takes a lock, waiting at most a while for another holder (a request of the administration must not hang behind an
    /// operator's backup of an hour: <c>lock_timeout</c> of its session ends the wait).
    /// </summary>
    /// <param name="masterConnectionString">The master database's connection.</param>
    /// <param name="key">The name of the lock.</param>
    /// <param name="wait">How long to wait: <see cref="TimeSpan.Zero"/> not at all, <see cref="Timeout.InfiniteTimeSpan"/>
    /// until it is free (only the cancellation ends the wait).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock, or <see langword="null"/> when another one held it all the while.</returns>
    /// <exception cref="InvalidOperationException">When the server is older than PostgreSQL 19.</exception>
    public static async Task<MasterLock?> TakeAsync(string masterConnectionString, string key, TimeSpan wait, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(SessionOf(masterConnectionString));
        try
        {
            await connection.OpenAsync(cancellationToken);

            // Before anything is asked of the server (reviews R5-N10, R5-A01): PostgreSQL 13 does not know
            // idle_session_timeout, and the start and every command failed there with 42704 instead of this refusal. The
            // server tells its version as the session begins.
            if (DatabaseInitializer.ServerVersionRefusal(VersionNumberOf(connection.PostgreSqlVersion)) is { } tooOld)
            {
                throw new InvalidOperationException(tooOld);
            }

            // The session holds the lock while it sits idle for hours (a backup): the server must not end it for being
            // idle (review R5-W02), whatever the role's or the database's settings say. The server probes its end too
            // (review R5-Z02): the lock of a server of the cabinet that lost its power is free after minutes, not after
            // the system's default of two hours.
            await using (var settings = new NpgsqlCommand(Settings, connection))
            {
                settings.Parameters.AddWithValue("keepalive", KeepAliveSeconds.ToString(CultureInfo.InvariantCulture));
                await settings.ExecuteNonQueryAsync(cancellationToken);
            }

            if (wait == TimeSpan.Zero)
            {
                // pg_try_advisory_lock returns whether it took it.
                await using var attempt = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@key, 0))", connection);
                attempt.Parameters.AddWithValue("key", key);
                if (await attempt.ExecuteScalarAsync(cancellationToken) is true)
                {
                    return new MasterLock(connection, key);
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
                    return new MasterLock(connection, key);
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

    /// <summary>
    /// The version a server told when the session began, as its <c>server_version_num</c> writes it.
    /// </summary>
    /// <param name="version">The version, e.g. 16.4.</param>
    /// <returns>The number, e.g. 160004.</returns>
    private static int VersionNumberOf(Version version) => (version.Major * 10000) + Math.Max(version.Minor, 0);

    /// <summary>
    /// Whether a connection string's host names a Unix domain socket (a path, or an abstract name after <c>@</c>), as
    /// Npgsql reads it; of several hosts, whether any does.
    /// </summary>
    /// <param name="host">The host or hosts.</param>
    /// <returns>The result.</returns>
    private static bool IsUnixSocket(string? host)
        => host is not null && host.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(static h => h[0] == '@' || Path.IsPathRooted(h));
}
