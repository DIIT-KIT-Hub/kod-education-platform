using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Configurations;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The queue of the jobs of one organization. Every moment that decides something (a lease, when a job is due, when it
/// expires) is of the database's clock: two workers may run on machines whose clocks differ.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit log.</param>
internal sealed class JobStore(OrganizationDbContext db, IAuditLogger audit)
{
    /// <summary>
    /// How long a worker is believed to be alive after it renewed its lease.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How many times the end of a job is written when its row changed meanwhile (the renewal of the lease changes it).
    /// </summary>
    private const int MaxSaves = 5;

    /// <summary>
    /// Takes one job: first one whose worker died, else the longest waiting one while none of the direction runs. Two
    /// workers that choose different rows at once meet the unique index of the running ones.
    /// </summary>
    private const string ClaimSql = """
        WITH due AS MATERIALIZED (
            SELECT j.id
            FROM background_jobs AS j
            WHERE j.direction = @direction
              AND ((j.state = 'Running' AND j.leased_until <= clock_timestamp())
                OR (j.state = 'Queued' AND j.next_attempt_at <= clock_timestamp() AND j.kind = ANY (@kinds)
                    AND NOT EXISTS (SELECT 1 FROM background_jobs AS r WHERE r.direction = @direction AND r.state = 'Running')))
            ORDER BY (j.state = 'Running') DESC, j.next_attempt_at, j.id
            LIMIT 1
            FOR UPDATE SKIP LOCKED)
        UPDATE background_jobs AS b
        SET state = 'Running', attempts = b.attempts + 1, lease_token = @token, leased_until = clock_timestamp() + @lease, started_at = COALESCE(b.started_at, clock_timestamp())
        FROM due
        WHERE b.id = due.id
        RETURNING b.*, b.xmin
        """;

    /// <summary>
    /// Renews a lease and tells whether the owner gave the job up.
    /// </summary>
    private const string RenewSql = """
        UPDATE background_jobs
        SET leased_until = clock_timestamp() + @lease
        WHERE id = @id AND lease_token = @token AND state = 'Running'
        RETURNING (cancel_requested_at IS NOT NULL) AS "Value"
        """;

    /// <summary>
    /// Gives a job back as if it had not been taken.
    /// </summary>
    private const string ReleaseSql = """
        UPDATE background_jobs
        SET state = 'Queued', attempts = GREATEST(attempts - 1, 0), lease_token = NULL, leased_until = NULL, next_attempt_at = clock_timestamp()
        WHERE id = @id AND lease_token = @token AND state = 'Running'
        """;

    /// <summary>
    /// Tells in how many seconds a worker has something to do: when the running job's lease ends, else when the first
    /// queued one is due.
    /// </summary>
    private const string DueSql = """
        SELECT EXTRACT(EPOCH FROM COALESCE(
            (SELECT leased_until FROM background_jobs WHERE direction = @direction AND state = 'Running'),
            (SELECT MIN(next_attempt_at) FROM background_jobs WHERE direction = @direction AND state = 'Queued' AND kind = ANY (@kinds))) - clock_timestamp())::double precision AS "Value"
        """;

    /// <summary>
    /// The moment by the clock of the database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The moment.</returns>
    public Task<DateTimeOffset> NowAsync(CancellationToken cancellationToken)
        => db.Database.SqlQuery<DateTimeOffset>($"SELECT clock_timestamp() AS \"Value\"").SingleAsync(cancellationToken);

    /// <summary>
    /// Takes one job of a direction.
    /// </summary>
    /// <param name="direction">The direction.</param>
    /// <param name="kinds">The kinds this version knows; the others wait for a worker that does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or <see langword="null"/> when none is due.</returns>
    public async Task<BackgroundJob?> ClaimAsync(JobDirection direction, string[] kinds, CancellationToken cancellationToken)
    {
        try
        {
            var claimed = await db.Set<BackgroundJob>()
                .FromSqlRaw(
                    ClaimSql,
                    new NpgsqlParameter<string>("direction", direction.ToString()),
                    new NpgsqlParameter<string[]>("kinds", kinds),
                    new NpgsqlParameter<Guid>("token", Guid.NewGuid()),
                    new NpgsqlParameter<TimeSpan>("lease", Lease))
                .AsNoTracking()
                .ToListAsync(cancellationToken);
            return claimed.Count == 0 ? null : claimed[0];
        }
        catch (Exception exception) when (DatabaseErrors.ViolatesUniqueIndex(exception, BackgroundJobConfiguration.RunningIndex))
        {
            // Another worker took a job of this direction at the same moment.
            return null;
        }
    }

    /// <summary>
    /// Renews the lease of a job.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of the job.</returns>
    public async Task<JobLease> RenewAsync(Guid id, Guid token, CancellationToken cancellationToken)
    {
        var answers = await db.Database.SqlQueryRaw<bool>(
                RenewSql,
                new NpgsqlParameter<Guid>("id", id),
                new NpgsqlParameter<Guid>("token", token),
                new NpgsqlParameter<TimeSpan>("lease", Lease))
            .ToListAsync(cancellationToken);
        if (answers.Count == 0)
        {
            return JobLease.Lost;
        }

        return answers[0] ? JobLease.CancelRequested : JobLease.Held;
    }

    /// <summary>
    /// Gives a job back without counting the attempt.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task ReleaseAsync(Guid id, Guid token, CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(ReleaseSql, [new NpgsqlParameter<Guid>("id", id), new NpgsqlParameter<Guid>("token", token)], cancellationToken);

    /// <summary>
    /// In how long a job of a direction can be taken.
    /// </summary>
    /// <param name="direction">The direction.</param>
    /// <param name="kinds">The kinds this version knows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left (none when it is due), or <see langword="null"/> when nothing waits.</returns>
    public async Task<TimeSpan?> FindDueAsync(JobDirection direction, string[] kinds, CancellationToken cancellationToken)
    {
        var seconds = await db.Database.SqlQueryRaw<double?>(
                DueSql,
                new NpgsqlParameter<string>("direction", direction.ToString()),
                new NpgsqlParameter<string[]>("kinds", kinds))
            .ToListAsync(cancellationToken);
        return seconds is [{ } left] ? TimeSpan.FromSeconds(Math.Max(0, left)) : null;
    }

    /// <summary>
    /// Ends an attempt: the change is saved only while the job is still this worker's.
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="change">Changes the job at the moment given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was saved; not when the lease was lost.</returns>
    public async Task<bool> SettleAsync(Guid id, Guid token, Action<BackgroundJob, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        for (var save = 1; ; save++)
        {
            db.DiscardChanges();
            audit.Discard();
            var now = await NowAsync(cancellationToken);
            var job = await db.Set<BackgroundJob>().FirstOrDefaultAsync(j => j.Id == id && j.LeaseToken == token && j.State == JobState.Running, cancellationToken);
            if (job is null)
            {
                return false;
            }

            change(job, now);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException) when (save < MaxSaves)
            {
                // The lease was renewed, or the owner gave the job up, between the reading and the save.
            }
        }
    }
}
