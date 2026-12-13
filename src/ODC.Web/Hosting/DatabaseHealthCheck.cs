using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Web.Hosting;

/// <summary>
/// The readiness of the cabinet (<c>/health/ready</c>): unhealthy without the master database (nobody can sign in),
/// degraded while an active organization is unavailable (its migration or preparation failed: it answers 503, the others
/// work), while the outbox holds dead messages (reactions that failed ten times: notifications, mails, participations
/// that never came) or while the e-mail queue holds dead e-mails (refused for good or failed every attempt: invitations,
/// codes, notices that never went; review R4-W02 — the operator's <c>email dead</c> lists them, <c>email retry</c> or
/// <c>email discard</c> clears them, else they go after <see cref="OutboxEmail.KeptDead"/>). The answer is the status
/// word only; which organization, message or e-mail failed is in the log.
/// </summary>
/// <param name="scopeFactory">Creates the scope of the master context.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Tells whether an organization's database is ready.</param>
/// <param name="outbox">The outbox counts of the dispatcher's last round.</param>
internal sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory, OrganizationRegistry registry, OrganizationSchema schema, OutboxStatus outbox) : IHealthCheck
{
    /// <summary>
    /// The tag of the checks the readiness endpoint runs.
    /// </summary>
    public const string ReadyTag = "ready";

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

        var deadEmails = await EmailAdministration.CountDeadAsync(master, cancellationToken);
        return deadEmails == 0 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded($"{deadEmails} e-mails are dead.");
    }
}
