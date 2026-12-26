using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The readiness is degraded while a stored file of a document is lost or changed and nobody acknowledged it; nothing is
/// asked while <see cref="LongTermOptions.Enabled"/> is off.
/// </summary>
/// <param name="alerts">The failed checks.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the reading in an organization.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class IntegrityHealthCheck(
    IntegrityAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<LongTermOptions> options,
    TimeProvider time,
    ILogger<IntegrityHealthCheck> logger) : OrganizationAlertsHealthCheck(alerts, registry, scopes, time, logger)
{
    /// <inheritdoc />
    protected override bool IsEnabled => options.Value.Enabled;

    /// <inheritdoc />
    protected override string Problem => "A stored file of a document is lost or changed (documents.integrity-failed in the audit trail).";

    /// <inheritdoc />
    protected override Task<int> CountAsync(IServiceProvider services, CancellationToken cancellationToken)
        => services.GetRequiredService<DocumentIntegrity>().CountOpenAsync(cancellationToken);
}
