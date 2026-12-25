using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Files;

namespace ODC.Web.Hosting;

/// <summary>
/// The disk of the private files (<c>/health/ready</c>): degraded while less than <c>Storage:AttachmentReserveMegabytes</c>
/// is free. Chats and requests take no new files then, documents and signatures still do — until the reserve is gone too,
/// so the operator has to make room now (audit RATE-01). With an object storage: degraded while the bucket does not answer
/// a list of one name within five seconds.
/// </summary>
/// <param name="space">Measures the disk.</param>
/// <param name="stores">Where the files are (null: the private folder).</param>
internal sealed class StorageHealthCheck(IStorageSpace space, BlobStores? stores = null) : IHealthCheck
{
    /// <summary>
    /// How long the object storage may take to answer.
    /// </summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!space.HasRoomFor(0))
        {
            return HealthCheckResult.Degraded("The disk of the private files is almost full: attachments are refused.");
        }

        return stores is null || await AnswersAsync(stores, cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("The object storage of the private files does not answer: files are neither stored nor opened.");
    }

    /// <summary>
    /// Whether the store answers in time.
    /// </summary>
    /// <param name="stores">Where the files are.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private static async Task<bool> AnswersAsync(BlobStores stores, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(Limit);
        try
        {
            return await stores.AnswersAsync(limited.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
