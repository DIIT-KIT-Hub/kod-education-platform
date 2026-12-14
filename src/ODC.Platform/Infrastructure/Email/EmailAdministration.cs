using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// The operator's tool for the dead e-mails (operator command <c>email</c>, review R4-W02), the counterpart of
/// <c>outbox</c>: a message that failed <see cref="OutboxEmail.MaxAttempts"/> times, one the mail server refused for good
/// and one that cannot be read or written stays dead for <see cref="OutboxEmail.KeptDead"/> — nothing sends it —, until
/// the operator, once the cause is fixed (the mail server's settings, a mistyped address corrected at the source),
/// brings it back (<see cref="RetryAsync(Guid?, CancellationToken)"/>: no attempt counted, due at once, so a running
/// sender takes it at its next round) or discards it (<see cref="DiscardAsync(Guid, CancellationToken)"/>). The lists
/// name the moments, the attempts, the last error and the recipient's domain only, never the address, subject or body
/// (a message may hold an activation code). Every change is audited in the platform's trail
/// (<see cref="AuditActions.EmailRetried"/>, <see cref="AuditActions.EmailDiscarded"/>) in the same save.
/// </summary>
/// <param name="scopeFactory">Creates the scope of the master database (and the encryption of the messages).</param>
/// <param name="time">The clock.</param>
public sealed class EmailAdministration(IServiceScopeFactory scopeFactory, TimeProvider time)
{
    /// <summary>
    /// The name of the audit entries' author: the operator at the server's console.
    /// </summary>
    internal const string Operator = "email";

    /// <summary>
    /// Gets how long a dead e-mail keeps the readiness check degraded after it died (review R4-Y05): long enough for a
    /// monitor polling <c>/health/ready</c> and an operator looking once a day to notice it, short of the
    /// <see cref="OutboxEmail.KeptDead"/> it is kept — one mistyped address made the cabinet degraded for a month. The
    /// moment it died is <see cref="OutboxEmail.FailedAt"/>; a message brought back that dies again counts anew.
    /// </summary>
    public static TimeSpan AlertWindow { get; } = TimeSpan.FromDays(1);

    /// <summary>
    /// Counts the dead e-mails: one read of the index on <c>(failed_at, next_attempt_at)</c>.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many messages are dead.</returns>
    public static Task<int> CountDeadAsync(MasterDbContext master, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        return master.OutboxEmails.CountAsync(static e => e.FailedAt != null, cancellationToken);
    }

    /// <summary>
    /// Counts the e-mails that died within <see cref="AlertWindow"/> before a moment (the readiness check turns
    /// degraded while there are any, reviews R4-W02, R4-Y05): one read of the index on <c>(failed_at,
    /// next_attempt_at)</c>.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many messages died recently.</returns>
    public static Task<int> CountRecentlyDeadAsync(MasterDbContext master, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        var since = now - AlertWindow;
        return master.OutboxEmails.CountAsync(e => e.FailedAt != null && e.FailedAt >= since, cancellationToken);
    }

    /// <summary>
    /// Lists the dead e-mails, oldest first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The dead e-mails.</returns>
    public Task<IReadOnlyList<DeadEmail>> ListDeadAsync(CancellationToken cancellationToken)
        => InMasterAsync((master, queue) => ListDeadAsync(master, queue, cancellationToken));

    /// <summary>
    /// Brings dead e-mails back: one, or every one.
    /// </summary>
    /// <param name="id">The message, or <see langword="null"/> for every dead one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages brought back (none: no dead message of that identifier).</returns>
    public Task<IReadOnlyList<DeadEmail>> RetryAsync(Guid? id, CancellationToken cancellationToken)
        => InMasterAsync((master, queue) => RetryAsync(master, queue, id, cancellationToken));

    /// <summary>
    /// Discards one dead e-mail for good.
    /// </summary>
    /// <param name="id">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message discarded, or <see langword="null"/> when no dead message has that identifier (a waiting one
    /// is never discarded).</returns>
    public Task<DeadEmail?> DiscardAsync(Guid id, CancellationToken cancellationToken)
        => InMasterAsync((master, queue) => DiscardAsync(master, queue, id, cancellationToken));

    /// <summary>
    /// Lists the dead e-mails of the master database.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="queue">The encryption of the messages (the recipient's domain).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The dead e-mails, oldest first.</returns>
    internal static async Task<IReadOnlyList<DeadEmail>> ListDeadAsync(MasterDbContext master, EmailQueue queue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        var dead = await master.OutboxEmails.AsNoTracking()
            .Where(static e => e.FailedAt != null)
            .OrderBy(static e => e.CreatedAt)
            .ThenBy(static e => e.Id)
            .ToListAsync(cancellationToken);
        return [.. dead.Select(e => Describe(e, queue))];
    }

    /// <summary>
    /// Brings dead e-mails back and audits each in the same save.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="queue">The encryption of the messages.</param>
    /// <param name="id">The message, or <see langword="null"/> for every dead one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages brought back, as they were.</returns>
    internal async Task<IReadOnlyList<DeadEmail>> RetryAsync(MasterDbContext master, EmailQueue queue, Guid? id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        var dead = await master.OutboxEmails
            .Where(e => e.FailedAt != null && (id == null || e.Id == id))
            .OrderBy(static e => e.CreatedAt)
            .ThenBy(static e => e.Id)
            .ToListAsync(cancellationToken);
        var now = time.GetUtcNow();
        List<DeadEmail> revived = [];
        foreach (var message in dead)
        {
            var before = Describe(message, queue);
            if (message.Revive(now))
            {
                revived.Add(before);
                master.Add(Entry(now, AuditActions.EmailRetried, before, string.Create(CultureInfo.InvariantCulture, $"E-mail to {before.RecipientDomain ?? "(unreadable)"} queued {before.CreatedAt:O}: dead since {before.DeadAt:O} after {before.Attempts} attempts ({before.Error}); due again at once")));
            }
        }

        if (revived.Count > 0)
        {
            await master.SaveChangesAsync(cancellationToken);
            queue.Wake();
        }

        return revived;
    }

    /// <summary>
    /// Discards one dead e-mail and audits it in the same save.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="queue">The encryption of the messages.</param>
    /// <param name="id">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message discarded, or <see langword="null"/>.</returns>
    internal async Task<DeadEmail?> DiscardAsync(MasterDbContext master, EmailQueue queue, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (await master.OutboxEmails.FirstOrDefaultAsync(e => e.Id == id && e.FailedAt != null, cancellationToken) is not { } message)
        {
            return null;
        }

        var gone = Describe(message, queue);
        master.OutboxEmails.Remove(message);
        master.Add(Entry(time.GetUtcNow(), AuditActions.EmailDiscarded, gone, string.Create(CultureInfo.InvariantCulture, $"E-mail to {gone.RecipientDomain ?? "(unreadable)"} queued {gone.CreatedAt:O}: dead since {gone.DeadAt:O} after {gone.Attempts} attempts; last error: {gone.Error}")));
        await master.SaveChangesAsync(cancellationToken);
        return gone;
    }

    /// <summary>
    /// Describes a message for the operator: the recipient's domain read from the encrypted message, nothing else of it.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="queue">The encryption of the messages.</param>
    /// <returns>Its description.</returns>
    private static DeadEmail Describe(OutboxEmail message, EmailQueue queue)
    {
        string? domain;
        try
        {
            var to = queue.Open(message.Payload).To;
            domain = to[(to.LastIndexOf('@') + 1)..];
        }
        catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or InvalidDataException or System.Text.Json.JsonException)
        {
            // The keys were replaced: the message cannot be read (nor sent).
            domain = null;
        }

        return new DeadEmail(message.Id, message.CreatedAt, message.Attempts, message.FailedAt, message.LastError, domain);
    }

    /// <summary>
    /// The audit entry of a change of the operator's.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="action">The action.</param>
    /// <param name="message">The message.</param>
    /// <param name="details">The details.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Entry(DateTimeOffset now, string action, DeadEmail message, string details)
        => new(now, action, null, Operator, nameof(OutboxEmail), message.Id.ToString(), details.Length <= 2000 ? details : details[..2000], null);

    /// <summary>
    /// Runs work on the e-mail queue of the master database in a scope of its own.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="work">The work, given the master database and the encryption of the messages.</param>
    /// <returns>Its result.</returns>
    private async Task<T> InMasterAsync<T>(Func<MasterDbContext, EmailQueue, Task<T>> work)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), scope.ServiceProvider.GetRequiredService<EmailQueue>());
    }
}
