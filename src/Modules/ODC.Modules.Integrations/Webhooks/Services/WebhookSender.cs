using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// Sends the due deliveries of an organization: claims a batch for a lease in a short transaction, calls the other servers
/// with no transaction open, and writes every outcome down. A server that stops in the middle leaves its batch to the end of
/// the lease, so a delivery is made at least once, and the other system tells a repetition by <c>ODC-Delivery</c>.
/// </summary>
/// <param name="client">Sends one delivery.</param>
/// <param name="secrets">Reads the secrets.</param>
/// <param name="schedule">When the next visit is due.</param>
/// <param name="metrics">The cabinet's metrics.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class WebhookSender(
    WebhookClient client,
    WebhookSecrets secrets,
    WebhookSchedule schedule,
    OdcMetrics metrics,
    IOptions<WebhookOptions> options,
    TimeProvider time,
    ILogger<WebhookSender> logger)
{
    /// <summary>
    /// How many deliveries a visit claims.
    /// </summary>
    public const int BatchSize = 20;

    /// <summary>
    /// The key of the advisory lock of an organization's queue ("ODCWEBHK").
    /// </summary>
    internal const long LockKey = 0x4F44_4357_4542_484B;

    /// <summary>
    /// How many servers of an organization are called at once.
    /// </summary>
    internal const int Parallelism = 5;

    /// <summary>
    /// How often an outcome that met a change of the webhook is written again.
    /// </summary>
    internal const int MaxSaves = 5;

    /// <summary>
    /// How long a claimed delivery is this server's: longer than a whole batch of servers that never answer.
    /// </summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Sends one batch.
    /// </summary>
    /// <param name="services">The services of a scope of the organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of attempts made.</returns>
    public async Task<int> VisitAsync(IServiceProvider services, Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var db = services.GetRequiredService<OrganizationDbContext>();
        var audit = services.GetRequiredService<IAuditLogger>();
        var claimed = await ClaimAsync(db, cancellationToken);
        if (claimed.Count > 0)
        {
            var ids = claimed.Select(static d => d.SubscriptionId).Distinct().ToList();
            var subscriptions = await db.WebhookSubscriptions.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(static s => s.Id, cancellationToken);
            var outcomes = new WebhookOutcome?[claimed.Count];
            try
            {
                await Parallel.ForAsync(0, claimed.Count, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken }, async (i, ct) =>
                    outcomes[i] = subscriptions.TryGetValue(claimed[i].SubscriptionId, out var subscription) ? await SendAsync(subscription, claimed[i], ct) : null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The server stops: what the receivers answered already is written down below, or they would get it twice
                // (review R9-F06).
            }

            for (var i = 0; i < claimed.Count; i++)
            {
                if (outcomes[i] is { } outcome)
                {
                    // An attempt that was made is written down even while the server stops.
                    await RecordAsync(db, audit, claimed[i].Id, outcome, CancellationToken.None);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        var next = await db.WebhookDeliveries
            .Where(d => d.Status == WebhookDeliveryStatus.Pending && db.Set<WebhookSubscription>().Any(s => s.Id == d.SubscriptionId && s.IsActive))
            .MinAsync(static d => (DateTimeOffset?)d.NextAttemptAt, cancellationToken);
        if (next is { } at)
        {
            schedule.Expect(organization.Id, at);
        }

        return claimed.Count;
    }

    /// <summary>
    /// Deletes the deliveries past their retention, and those that wait for a webhook nobody switched on again.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of deleted rows.</returns>
    internal async Task<int> PruneAsync(OrganizationDbContext db, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var delivered = now.AddDays(-options.Value.DeliveredRetentionDays);
        var dead = now.AddDays(-options.Value.DeadRetentionDays);
        var deleted = await db.WebhookDeliveries
            .Where(d => (d.Status == WebhookDeliveryStatus.Delivered && d.FinishedAt < delivered) || (d.Status == WebhookDeliveryStatus.Dead && d.FinishedAt < dead))
            .OrderBy(static d => d.FinishedAt)
            .ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        return deleted + await db.WebhookDeliveries
            .Where(d => d.Status == WebhookDeliveryStatus.Pending && d.CreatedAt < dead && db.Set<WebhookSubscription>().Any(s => s.Id == d.SubscriptionId && !s.IsActive))
            .OrderBy(static d => d.NextAttemptAt)
            .ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
    }

    /// <summary>
    /// Claims the due deliveries of the active webhooks for a lease.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The claimed deliveries, the longest waiting first; none while another server claims.</returns>
    internal async Task<IReadOnlyList<WebhookDelivery>> ClaimAsync(OrganizationDbContext db, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var lease = now + Lease;
        var claimed = await ModelRules.InTransactionAsync<List<WebhookDelivery>>(
            db,
            async ct =>
            {
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"").SingleAsync(ct))
                {
                    return [];
                }

                // Chosen in a materialized query, read once: a plan may read a subquery with SKIP LOCKED again and take more.
                return await db.WebhookDeliveries.FromSql($"""
                    WITH due AS MATERIALIZED (
                        SELECT d.id FROM webhook_deliveries AS d
                        JOIN webhook_subscriptions AS s ON s.id = d.subscription_id
                        WHERE d.status = 'Pending' AND d.next_attempt_at <= {now} AND s.is_active
                        ORDER BY d.next_attempt_at, d.id LIMIT {BatchSize} FOR UPDATE OF d SKIP LOCKED)
                    UPDATE webhook_deliveries AS e SET next_attempt_at = {lease} FROM due WHERE e.id = due.id RETURNING e.*
                    """).AsNoTracking().ToListAsync(ct);
            },
            cancellationToken);
        return [.. claimed.OrderBy(static d => d.CreatedAt).ThenBy(static d => d.Id)];
    }

    /// <summary>
    /// Writes an outcome down: of the delivery, and of the webhook, which may be switched off by it.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="audit">The audit trail.</param>
    /// <param name="deliveryId">The delivery.</param>
    /// <param name="outcome">The outcome.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task RecordAsync(OrganizationDbContext db, IAuditLogger audit, Guid deliveryId, WebhookOutcome outcome, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxSaves; attempt++)
        {
            db.DiscardChanges();
            audit.Discard();
            var delivery = await db.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId, cancellationToken);
            var subscription = delivery is null ? null : await db.WebhookSubscriptions.FirstOrDefaultAsync(s => s.Id == delivery.SubscriptionId, cancellationToken);
            if (delivery is null || subscription is null)
            {
                // The webhook was deleted while its server was being called.
                return;
            }

            Apply(delivery, subscription, outcome, audit);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                metrics.RecordWebhook(delivery.Status switch
                {
                    WebhookDeliveryStatus.Delivered => "delivered",
                    WebhookDeliveryStatus.Dead => "dead",
                    _ => "retried",
                });
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxSaves)
            {
                // Somebody changed the webhook meanwhile: decided again on what it is now.
            }
        }
    }

    /// <summary>
    /// Logs a failed attempt: the host only, since the rest of an address may hold a token.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="deliveryId">The delivery.</param>
    /// <param name="host">The host.</param>
    /// <param name="failure">Why.</param>
    /// <param name="status">The status.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivery {DeliveryId} to {Host} failed: {Failure} {Status}")]
    private static partial void LogFailed(ILogger logger, Guid deliveryId, string host, WebhookFailure? failure, int? status);

    /// <summary>
    /// Logs a webhook the cabinet switched off.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="subscriptionId">The webhook.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook {SubscriptionId} was switched off: {Reason}")]
    private static partial void LogDisabled(ILogger logger, Guid subscriptionId, WebhookDisabling? reason);

    /// <summary>
    /// Changes the delivery and the webhook by an outcome.
    /// </summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="subscription">The webhook.</param>
    /// <param name="outcome">The outcome.</param>
    /// <param name="audit">The audit trail.</param>
    private void Apply(WebhookDelivery delivery, WebhookSubscription subscription, WebhookOutcome outcome, IAuditLogger audit)
    {
        var now = time.GetUtcNow();
        if (outcome.Failure is not { } failure)
        {
            delivery.Succeeded(outcome.StatusCode ?? StatusCodes.Status200OK, now);
            subscription.Succeeded();
            return;
        }

        delivery.Failed(failure, outcome.StatusCode, now);
        if (!subscription.Failed(outcome.IsGone, options.Value.DisableAfterFailures, now))
        {
            return;
        }

        LogDisabled(logger, subscription.Id, subscription.DisabledReason);
        var reason = subscription.DisabledReason == WebhookDisabling.Gone
            ? "сервер відповів, що адреси більше немає (410)"
            : $"невдалих спроб поспіль: {subscription.ConsecutiveFailures}";
        audit.Add(AuditActions.WebhookDisabled, nameof(WebhookSubscription), subscription.Id.ToString(), $"{WebhookService.Describe(subscription)}: {reason}", AuditTrail.Organization);
    }

    /// <summary>
    /// Sends a delivery.
    /// </summary>
    /// <param name="subscription">The webhook.</param>
    /// <param name="delivery">The delivery.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, or <see langword="null"/> when the server stopped before there was one.</returns>
    private async Task<WebhookOutcome?> SendAsync(WebhookSubscription subscription, WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        var outcome = secrets.Read(subscription.Id, subscription.Secret) is { } secret
            ? await client.SendAsync(subscription.Url, secret, delivery, cancellationToken)
            : new WebhookOutcome(null, WebhookFailure.SecretUnreadable);
        if (outcome.Failure is not null)
        {
            var host = WebhookService.HostOf(subscription.Url);
            LogFailed(logger, delivery.Id, host, outcome.Failure, outcome.StatusCode);
        }

        return outcome;
    }
}
