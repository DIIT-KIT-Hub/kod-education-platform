using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// How often one person sends the same document for signing: every time its signers are notified anew, so withdrawing and
/// sending it over and over would flood them (audit OBJ-04). It is counted where the document is sent, since a draft is
/// saved, sent and withdrawn at the same addresses. Each server counts in its own memory, so it enforces its share of the
/// cabinet's limit (<see cref="RateLimitShare"/>, review RATE-N1).
/// </summary>
/// <param name="settings">The limits.</param>
/// <param name="organizations">How many servers the cabinet runs on.</param>
internal sealed class SubmissionLimits(IOptions<DocumentRateLimitOptions> settings, IOptions<OrganizationOptions> organizations) : IDisposable
{
    /// <summary>
    /// The window of the limit.
    /// </summary>
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    /// <summary>
    /// The counts, one per person and document.
    /// </summary>
    private readonly PartitionedRateLimiter<(Guid Person, Guid Document)> _limiter = PartitionedRateLimiter.Create<(Guid Person, Guid Document), (Guid Person, Guid Document)>(
        key => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(settings.Value.DocumentSubmissions, organizations.Value.Servers), Window = Window }));

    /// <inheritdoc />
    public void Dispose() => _limiter.Dispose();

    /// <summary>
    /// Counts one more sending of a document.
    /// </summary>
    /// <param name="person">Who sends it.</param>
    /// <param name="document">The document.</param>
    /// <returns>Success, or the refusal when it was sent too often.</returns>
    public Result Count(Guid person, Guid document)
    {
        using var lease = _limiter.AttemptAcquire((person, document));
        return lease.IsAcquired
            ? Result.Success()
            : new Error("too_many_requests", Texts.T("Цей документ надто часто надсилали на підпис. Спробуйте пізніше."), ErrorType.TooManyRequests);
    }
}
