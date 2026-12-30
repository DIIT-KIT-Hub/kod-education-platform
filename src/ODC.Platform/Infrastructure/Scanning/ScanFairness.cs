using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// The shares of the scanner's lane: one person has at most <see cref="MostPerPerson"/> files scanned at once, the rest of
/// theirs wait in a short line of their own. Without it one person's slow archives held every scan of the process, and
/// everybody else's uploads and signatures were refused (review R4-E01).
/// </summary>
public sealed class ScanFairness : IDisposable
{
    /// <summary>
    /// The most files of one person scanned at once.
    /// </summary>
    internal const int MostPerPerson = 2;

    /// <summary>
    /// How many more files of a person wait; one beyond them is refused at once.
    /// </summary>
    internal const int WaitingPerPerson = 20;

    /// <summary>
    /// The limiter: one partition per person.
    /// </summary>
    private readonly PartitionedRateLimiter<string> _limiter;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanFairness"/> class: a scan at least is left to the others, unless
    /// the lane has a single one.
    /// </summary>
    /// <param name="options">The settings of the scanner.</param>
    public ScanFairness(IOptions<AntivirusOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var share = Math.Clamp(options.Value.MaxConcurrentScans - 1, 1, MostPerPerson);
        _limiter = PartitionedRateLimiter.Create<string, string>(person => RateLimitPartition.GetConcurrencyLimiter(
            person,
            _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = share,
                QueueLimit = WaitingPerPerson,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            }));
    }

    /// <summary>
    /// Gets or sets how long a file waits in its person's line (the tests shorten it).
    /// </summary>
    internal TimeSpan PersonWait { get; set; } = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public void Dispose() => _limiter.Dispose();

    /// <summary>
    /// Takes a place among the scans of a person, waiting in their line when they have none free.
    /// </summary>
    /// <param name="person">The person: an account, an invitation or a client address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The place, to be released when the file is scanned, or <see langword="null"/> when the line is full or the
    /// wait was too long.</returns>
    internal async ValueTask<RateLimitLease?> EnterAsync(string person, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(PersonWait);
        try
        {
            var lease = await _limiter.AcquireAsync(person, 1, waiting.Token);
            if (lease.IsAcquired)
            {
                return lease;
            }

            lease.Dispose();
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
