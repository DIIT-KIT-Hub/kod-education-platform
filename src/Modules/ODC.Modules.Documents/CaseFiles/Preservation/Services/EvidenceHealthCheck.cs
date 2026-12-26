using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The readiness is degraded while evidence records wait for a renewal longer than the settings allow: past the end of the
/// authority's certificate a renewal proves nothing any more. Nothing is asked while <see cref="PreservationOptions.Enabled"/>
/// is off.
/// </summary>
/// <param name="alerts">The late renewals.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the reading in an organization.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class EvidenceHealthCheck(
    EvidenceAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<PreservationOptions> options,
    TimeProvider time,
    ILogger<EvidenceHealthCheck> logger) : OrganizationAlertsHealthCheck(alerts, registry, scopes, time, logger)
{
    /// <summary>
    /// The clock the lateness is counted by.
    /// </summary>
    private readonly TimeProvider _clock = time;

    /// <inheritdoc />
    protected override bool IsEnabled => options.Value.Enabled;

    /// <inheritdoc />
    protected override string Problem => "The renewal of evidence records of closed cases is overdue (casefiles.evidence-failed in the audit trail, the log).";

    /// <inheritdoc />
    protected override Task<int> CountAsync(IServiceProvider services, CancellationToken cancellationToken)
        => EvidenceSchedule.CountOverdueAsync(services.GetRequiredService<OrganizationDbContext>(), options.Value, _clock.GetUtcNow(), cancellationToken);
}
