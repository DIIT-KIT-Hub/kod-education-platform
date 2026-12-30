using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The readiness is degraded while an act of destruction is being carried out for longer than <see cref="Longest"/>: something
/// stops it (a legal hold placed since, a file the storage does not delete), or the worker does not run. The acts themselves tell
/// it, so every process asks the organizations' databases.
/// </summary>
/// <param name="alerts">The acts that stopped.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the reading in an organization.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class DestructionHealthCheck(
    DestructionAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    TimeProvider time,
    ILogger<DestructionHealthCheck> logger) : OrganizationAlertsHealthCheck(alerts, registry, scopes, time, logger)
{
    /// <summary>
    /// How long an execution may take before somebody has to look.
    /// </summary>
    public static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    /// <summary>
    /// The clock the length of an execution is counted by.
    /// </summary>
    private readonly TimeProvider _clock = time;

    /// <inheritdoc />
    protected override bool IsEnabled => true;

    /// <inheritdoc />
    protected override string Problem => "An act of destruction has been under way for more than a day (the log of the background work names it and what stops it).";

    /// <inheritdoc />
    protected override Task<int> CountAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var before = _clock.GetUtcNow() - Longest;
        return services.GetRequiredService<OrganizationDbContext>().DestructionActs
            .CountAsync(a => a.State == DestructionActState.Executing && a.ExecutionStartedAt < before, cancellationToken);
    }
}
