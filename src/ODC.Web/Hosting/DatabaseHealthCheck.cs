using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Web.Hosting;

/// <summary>
/// The readiness of the cabinet (<c>/health/ready</c>): unhealthy without the master database (nobody can sign in),
/// degraded while an active organization is unavailable (its migration or preparation failed: it answers 503, the others
/// work) or while the outbox holds dead messages (reactions that failed ten times: notifications, mails, participations
/// that never came). The answer is the status word only; which organization or message failed is in the log.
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
        if (!await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database.CanConnectAsync(cancellationToken))
        {
            return HealthCheckResult.Unhealthy("The master database cannot be reached.");
        }

        var unavailable = (await registry.GetAllAsync(cancellationToken)).Count(o => o.IsActive && !schema.IsCurrent(o));
        if (unavailable > 0)
        {
            return HealthCheckResult.Degraded($"{unavailable} organizations are unavailable.");
        }

        return outbox.Dead == 0 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded($"{outbox.Dead} outbox messages are dead.");
    }
}
