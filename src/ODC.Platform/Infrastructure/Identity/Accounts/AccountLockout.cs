using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// Identity's lockout of an account (<c>AccessFailedCount</c>, <c>LockoutEnd</c>: wrong second-factor codes and wrong
/// current passwords) counted in the database, atomically (review R1-Q01). Every attempt is reserved before its code or
/// password is checked: one <c>UPDATE</c>, which PostgreSQL runs one at a time per row, counts it and checks the lockout,
/// so parallel requests — of one pending sign-in or of many, one per right password — never check more than
/// <see cref="LockoutOptions.MaxFailedAccessAttempts"/> codes together; Identity's own counting read the count, added one
/// in memory and saved the row, so parallel failures lost their counts on the concurrency stamp. A right answer takes its
/// reservation (and the lockout it started) back.
/// </summary>
/// <remarks>
/// <para>
/// The failures are not reset when the account locks out: while they stay at the threshold every further failure locks
/// it again, so after a lockout a guesser gets one try per lockout, never a fresh allowance. A completed sign-in, a right
/// confirmation code (<c>IdentityService.VerifyAuthenticatorCodeAsync</c>), an administrator's unlock and an
/// administrator's password reset (review R1-W02) reset them; a right password does not, nor does a right code of a sign-in
/// until the sign-in completes (it only takes its own reservation back). <c>AccessFailedCount</c> is therefore the count of
/// wrong answers in a row, and every lock past the threshold lasts twice as long as the one before (review R1-V03:
/// 15 minutes, 30, an hour, …), up to <see cref="AccountLockoutOptions.LongestLockout"/>, so a guesser who knows the
/// password gets a handful of tries a day instead of one every quarter of an hour.
/// </para>
/// <para>
/// Each lock tells the owner by e-mail (<see cref="NotifyAsync"/>): someone who reached the second factor knows the
/// password. The notice is queued in the save that records it (<c>User.LockoutNoticeSentAt</c>, claimed by one
/// conditional <c>UPDATE</c>), once per lock and at most once per <see cref="AccountLockoutOptions.NoticeInterval"/>,
/// whichever request locked it.
/// </para>
/// <para>
/// Each statement gives the row a new concurrency stamp, and the account loaded by the request (the context Identity's
/// store uses) takes the new values as its own, so a later save of the request goes through, while a stale save of
/// another request fails on the stamp instead of writing an old count back.
/// </para>
/// </remarks>
/// <param name="db">The master database context of the request (Identity's store uses the same one).</param>
/// <param name="identity">The Identity options (the threshold and the duration of the first lockout).</param>
/// <param name="lockout">The growth of the lockouts and the notices.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="timeProvider">The clock (the one Identity's <see cref="UserManager{TUser}"/> reads).</param>
public sealed class AccountLockout(
    MasterDbContext db,
    IOptions<IdentityOptions> identity,
    IOptions<AccountLockoutOptions> lockout,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Reserves an attempt: counts it unless the account is locked out, and locks it out when the count reaches the
    /// threshold: for the first lockout's duration, twice as long for every failure past it, at most the longest lockout.
    /// </summary>
    /// <param name="user">The account (its values are updated to the database's).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservation: refused while the account is locked out.</returns>
    public async Task<LockoutReservation> ReserveAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var options = identity.Value.Lockout;

        // Identity's UserManager reads the lockout with the application's TimeProvider, so the reservation does too: one
        // clock decides for both whether the account is locked out.
        var now = Truncate(timeProvider.GetUtcNow());
        var first = options.DefaultLockoutTimeSpan.TotalSeconds;
        var longest = Math.Max(first, lockout.Value.LongestLockout.TotalSeconds);
        var threshold = options.MaxFailedAccessAttempts;
        var id = user.Id;
        var stamp = Guid.NewGuid().ToString();
        var rows = await db.Database.SqlQuery<Outcome>($"""
            WITH attempt AS (
                UPDATE users AS u SET
                    access_failed_count = u.access_failed_count + 1,
                    lockout_end = CASE
                        WHEN u.lockout_enabled AND u.access_failed_count + 1 >= {threshold} THEN {now} + make_interval(secs => LEAST(
                            {longest}::float8,
                            {first}::float8 * power(2::float8, LEAST(u.access_failed_count + 1 - {threshold}, 30)::float8)))
                        ELSE u.lockout_end END,
                    concurrency_stamp = {stamp}
                WHERE u.id = {id} AND (u.lockout_end IS NULL OR u.lockout_end <= {now})
                RETURNING u.access_failed_count, u.lockout_end)
            SELECT true AS allowed, access_failed_count AS failures, lockout_end AS locked_until, {stamp} AS stamp FROM attempt
            UNION ALL
            SELECT false, u.access_failed_count, u.lockout_end, u.concurrency_stamp FROM users AS u
            WHERE u.id = {id} AND NOT EXISTS (SELECT 1 FROM attempt)
            """).ToListAsync(cancellationToken);

        // No row at all: the account is gone (or its lockout was written by a commit this snapshot does not see); refused.
        if (rows.Count == 0)
        {
            return new LockoutReservation(false, threshold, null, false);
        }

        var outcome = rows[0];
        Adopt(user, outcome);
        var locks = outcome.Allowed && outcome.LockedUntil > now && outcome.Failures >= threshold;
        return new LockoutReservation(outcome.Allowed, outcome.Failures, outcome.LockedUntil, locks);
    }

    /// <summary>
    /// Takes a reservation back after a right answer: it does not count, and the lockout it started ends.
    /// </summary>
    /// <param name="user">The account (its values are updated to the database's).</param>
    /// <param name="reservation">The reservation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReleaseAsync(User user, LockoutReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Allowed)
        {
            return;
        }

        var id = user.Id;
        var locks = reservation.Locks;
        var stamp = Guid.NewGuid().ToString();
        var rows = await db.Database.SqlQuery<Outcome>($"""
            WITH released AS (
                UPDATE users AS u SET
                    access_failed_count = GREATEST(u.access_failed_count - 1, 0),
                    lockout_end = CASE WHEN {locks} THEN NULL ELSE u.lockout_end END,
                    concurrency_stamp = {stamp}
                WHERE u.id = {id}
                RETURNING u.access_failed_count, u.lockout_end)
            SELECT true AS allowed, access_failed_count AS failures, lockout_end AS locked_until, {stamp} AS stamp FROM released
            """).ToListAsync(cancellationToken);
        if (rows.Count > 0)
        {
            Adopt(user, rows[0]);
        }
    }

    /// <summary>
    /// Tells the owner that a wrong answer locked the account (review R1-V03): claims the notice of this lock on the
    /// account's row and queues the e-mail in the same save, so a notice goes out once per lock, at most once per
    /// <see cref="AccountLockoutOptions.NoticeInterval"/>, and never without its record or the record without it. Called
    /// after a wrong answer whose reservation locked the account; nothing happens otherwise, or without e-mail.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="reservation">The reservation of the wrong answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a notice was queued.</returns>
    public async Task<bool> NotifyAsync(User user, LockoutReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Locks || reservation.LockedUntil is not { } until || !outbox.IsEnabled || string.IsNullOrEmpty(user.Email))
        {
            return false;
        }

        if (db.Database.CurrentTransaction is not null)
        {
            return await ClaimNoticeAsync(user, reservation.Failures, until, cancellationToken);
        }

        return await ModelRules.InTransactionAsync(db, ct => ClaimNoticeAsync(user, reservation.Failures, until, ct), cancellationToken);
    }

    /// <summary>
    /// Cuts a moment to the microseconds PostgreSQL keeps, so a value read back equals the one written.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The moment in whole microseconds.</returns>
    private static DateTimeOffset Truncate(DateTimeOffset moment) => moment.AddTicks(-(moment.Ticks % 10));

    /// <summary>
    /// Sets a property of a tracked account to a value the database already holds.
    /// </summary>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="property">The property.</param>
    /// <param name="value">The value.</param>
    private static void Adopt<T>(PropertyEntry<User, T> property, T value)
    {
        property.OriginalValue = value;
        property.CurrentValue = value;
        property.IsModified = false;
    }

    /// <summary>
    /// Claims the notice of a lock on the account's row and queues the e-mail in the same save (inside a transaction).
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="failures">The wrong answers in a row.</param>
    /// <param name="until">The end of the lock the notice is about.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a notice was queued.</returns>
    private async Task<bool> ClaimNoticeAsync(User user, int failures, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var now = Truncate(timeProvider.GetUtcNow());
        var since = now - lockout.Value.NoticeInterval;
        var id = user.Id;

        // Only the lock this answer started (another request may have locked it again since) and only when no notice
        // went out within the interval: parallel wrong answers that locked it together send one notice.
        var claimed = await db.Database.ExecuteSqlAsync(
            $"UPDATE users SET lockout_notice_sent_at = {now} WHERE id = {id} AND lockout_end = {until} AND (lockout_notice_sent_at IS NULL OR lockout_notice_sent_at <= {since})",
            cancellationToken);
        if (claimed == 0)
        {
            return false;
        }

        var entry = db.Entry(user);
        if (entry.State == EntityState.Detached)
        {
            user.LockoutNoticeSentAt = now;
        }
        else
        {
            Adopt(entry.Property(static u => u.LockoutNoticeSentAt), (DateTimeOffset?)now);
        }

        outbox.Enqueue(AccountEmails.SecondFactorLockout(user, failures, until, emailOptions.Value.SiteUrl));
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Makes the database's values of the account its own: the current and the original values of the loaded account, so
    /// neither counts as a change of the request.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="outcome">The row the statement returned.</param>
    private void Adopt(User user, Outcome outcome)
    {
        var entry = db.Entry(user);
        if (entry.State == EntityState.Detached)
        {
            user.AccessFailedCount = outcome.Failures;
            user.LockoutEnd = outcome.LockedUntil;
            user.ConcurrencyStamp = outcome.Stamp;
            return;
        }

        Adopt(entry.Property(static u => u.AccessFailedCount), outcome.Failures);
        Adopt(entry.Property(static u => u.LockoutEnd), outcome.LockedUntil);
        Adopt(entry.Property(static u => u.ConcurrencyStamp), outcome.Stamp);
    }

    /// <summary>
    /// The row of a statement.
    /// </summary>
    /// <param name="Allowed">Whether the attempt was counted (the account was not locked out).</param>
    /// <param name="Failures">The failures counted now.</param>
    /// <param name="LockedUntil">The end of the lockout, if any.</param>
    /// <param name="Stamp">The row's concurrency stamp.</param>
    private sealed record Outcome(bool Allowed, int Failures, DateTimeOffset? LockedUntil, string? Stamp);
}
