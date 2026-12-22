using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Shared.Files;

namespace ODC.Web.Hosting;

/// <summary>
/// The disk of the private files (<c>/health/ready</c>): degraded while less than <c>Storage:AttachmentReserveMegabytes</c>
/// is free. Chats and requests take no new files then, documents and signatures still do — until the reserve is gone too,
/// so the operator has to make room now (audit RATE-01).
/// </summary>
/// <param name="space">Measures the disk.</param>
internal sealed class StorageHealthCheck(IStorageSpace space) : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(space.HasRoomFor(0)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The disk of the private files is almost full: attachments are refused."));
}
