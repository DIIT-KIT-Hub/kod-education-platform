using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// How many files one person imports a day (<see cref="ImportOptions.FilesPerDay"/>). A trial import counts for nothing here:
/// the limit of requests holds it.
/// </summary>
/// <param name="options">The settings of the import.</param>
/// <param name="organizations">The number of servers, among which the limit is shared.</param>
internal sealed class ImportLimits(IOptions<ImportOptions> options, IOptions<OrganizationOptions> organizations) : IDisposable
{
    /// <summary>
    /// The files of every person.
    /// </summary>
    private readonly PartitionedRateLimiter<Guid> _files = PartitionedRateLimiter.Create<Guid, Guid>(
        key => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(options.Value.FilesPerDay, organizations.Value.Servers), Window = TimeSpan.FromDays(1) }));

    /// <inheritdoc />
    public void Dispose() => _files.Dispose();

    /// <summary>
    /// Counts the files of one import.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="files">How many files they import.</param>
    /// <returns>Success, or the refusal when the day's files would be exceeded.</returns>
    public Result Count(Guid person, int files)
    {
        var limit = RateLimitShare.Of(options.Value.FilesPerDay, organizations.Value.Servers);
        using var lease = files > limit ? null : _files.AttemptAcquire(person, files);
        if (lease is { IsAcquired: true })
        {
            return Result.Success();
        }

        TimeSpan wait = TimeSpan.FromDays(1);
        if (lease is not null && lease.TryGetMetadata(MetadataName.RetryAfter, out var after))
        {
            wait = after;
        }

        return new Error("too_many_requests", Texts.T("За день можна імпортувати не більше {0} файлів. Спробуйте завтра.", options.Value.FilesPerDay), ErrorType.TooManyRequests) { RetryAfter = wait };
    }
}
