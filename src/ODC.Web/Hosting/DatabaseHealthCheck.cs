using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Web.Hosting;

/// <summary>
/// The readiness of the cabinet (<c>/health/ready</c>): unhealthy without the master database (nobody can sign in),
/// degraded while an active organization is unavailable (its migration or preparation failed: it answers 503, the others
/// work), while the outbox holds dead messages (reactions that failed ten times: notifications, mails, participations
/// that never came), for a day after this process could not write the events of a change to the outbox at all
/// (<see cref="OutboxStatus.AlertWindow"/>) or while an e-mail died within the last <see cref="EmailAdministration.AlertWindow"/> (refused for
/// good or failed every attempt: invitations, codes, notices that never went; review R4-W02 — the operator's
/// <c>email dead</c> lists them, <c>email retry</c> or <c>email discard</c> clears them, else they go after
/// <see cref="ODC.Platform.Shared.Email.EmailOptions.DeadRetentionDays"/>; review R4-Y05: a single mistyped address formerly kept the cabinet degraded for
/// those 30 days, which taught the operators to ignore the check), or while the newest verification of an audit trail's
/// chain found it broken (<see cref="AuditTrails"/>: until a verification finds it whole or the operator accepts it), while no whole verification of a trail came to its end for two
/// intervals (review R5-C07; told by the process that verifies: <see cref="AuditTrails.CountOverdue"/>), or while the PostgreSQL server lacks the known security
/// fixes (<see cref="PostgresReleases"/>). The answer is the status word only; which
/// organization, message or e-mail failed is in the log.
/// </summary>
/// <param name="scopeFactory">Creates the scope of the master context.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Tells whether an organization's database is ready.</param>
/// <param name="outbox">The outbox counts of the dispatcher's last round.</param>
/// <param name="trails">The chains of the audit trails.</param>
/// <param name="options">The settings of the database server.</param>
/// <param name="time">The clock.</param>
internal sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory, OrganizationRegistry registry, OrganizationSchema schema, OutboxStatus outbox, AuditTrails trails, IOptions<DatabaseOptions> options, TimeProvider time) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        if (!await master.Database.CanConnectAsync(cancellationToken))
        {
            return HealthCheckResult.Unhealthy("The master database cannot be reached.");
        }

        var unavailable = (await registry.GetAllAsync(cancellationToken)).Count(o => o.IsActive && !schema.IsCurrent(o));
        if (unavailable > 0)
        {
            return HealthCheckResult.Degraded($"{unavailable} organizations are unavailable.");
        }

        if (outbox.Dead > 0)
        {
            return HealthCheckResult.Degraded($"{outbox.Dead} outbox messages are dead.");
        }

        var lost = outbox.CountLost(time.GetUtcNow());
        if (lost > 0)
        {
            return HealthCheckResult.Degraded($"{lost} integration events were lost within the last day.");
        }

        var brokenTrails = await trails.CountBrokenAsync(master, cancellationToken);
        if (brokenTrails > 0)
        {
            return HealthCheckResult.Degraded($"{brokenTrails} audit trails have a broken chain.");
        }

        // Never verified whole in time: nothing says that the older entries are as they were written.
        var overdueTrails = trails.CountOverdue();
        if (overdueTrails > 0)
        {
            return HealthCheckResult.Degraded($"{overdueTrails} audit trails were not verified whole in time.");
        }

        var deadEmails = await EmailAdministration.CountRecentlyDeadAsync(master, time.GetUtcNow(), cancellationToken);
        if (deadEmails > 0)
        {
            return HealthCheckResult.Degraded($"{deadEmails} e-mails died within the last day.");
        }

        return PostgresReleases.WarningOf("PostgreSQL server", await PostgresReleases.VersionOfAsync(master, cancellationToken), options.Value.MinimumServerVersion) is { } outdated
            ? HealthCheckResult.Degraded(outdated)
            : HealthCheckResult.Healthy();
    }
}
