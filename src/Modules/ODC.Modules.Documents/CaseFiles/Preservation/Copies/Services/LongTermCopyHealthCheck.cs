using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Degrades the readiness while a long-term copy is damaged or its renewal is late (every process asks the databases, so a worker
/// that stopped does not hide it).
/// </summary>
/// <param name="alerts">What the last rounds found.</param>
/// <param name="registry">The organizations.</param>
/// <param name="scopes">Work in their databases.</param>
/// <param name="options">Whether copies are made.</param>
/// <param name="preservation">When a renewal is late.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class LongTermCopyHealthCheck(
    LongTermCopyAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<LongTermCopyOptions> options,
    IOptions<PreservationOptions> preservation,
    TimeProvider time,
    ILogger<LongTermCopyHealthCheck> logger) : OrganizationAlertsHealthCheck(alerts, registry, scopes, time, logger)
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _clock = time;

    /// <inheritdoc />
    protected override bool IsEnabled => options.Value.Enabled;

    /// <inheritdoc />
    protected override string Problem => "Long-term copies of signed documents are damaged or their renewal is overdue (casefiles.copy-* in the audit trail, the log).";

    /// <inheritdoc />
    protected override Task<int> CountAsync(IServiceProvider services, CancellationToken cancellationToken)
        => services.GetRequiredService<LongTermCopySchedule>().CountTroubledAsync(preservation.Value, _clock.GetUtcNow(), cancellationToken);
}
