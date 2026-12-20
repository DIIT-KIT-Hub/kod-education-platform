using System.Threading.RateLimiting;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// The shares of the image queue: a limiter of concurrent images per person (a partition for each person and kind of
/// image, made when needed and dropped when idle), held for the whole server.
/// </summary>
internal sealed class ImageFairness : IDisposable
{
    /// <summary>
    /// How many images of one person wait in their own line behind the ones being processed.
    /// </summary>
    public const int PersonQueue = 4;

    /// <summary>
    /// How long an image waits in its person's line before the server answers "busy".
    /// </summary>
    public static readonly TimeSpan PersonWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The limiter: one partition per person and kind of image.
    /// </summary>
    private readonly PartitionedRateLimiter<(Guid Person, bool Photo)> _limiter;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageFairness"/> class with the shares of this machine: a person
    /// holds at most half the slots of the shared queue (at least one) and one profile photo.
    /// </summary>
    public ImageFairness()
        : this(Math.Max(1, Environment.ProcessorCount / 4), 1, PersonQueue)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageFairness"/> class.
    /// </summary>
    /// <param name="imagesPerPerson">How many news and chat images one person may have in work at once.</param>
    /// <param name="photosPerPerson">How many profile photos one person may have in work at once.</param>
    /// <param name="queuePerPerson">How many more of a person's images may wait.</param>
    public ImageFairness(int imagesPerPerson, int photosPerPerson, int queuePerPerson)
    {
        _limiter = PartitionedRateLimiter.Create<(Guid Person, bool Photo), (Guid, bool)>(key => RateLimitPartition.GetConcurrencyLimiter(
            key,
            _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = key.Photo ? photosPerPerson : imagesPerPerson,
                QueueLimit = queuePerPerson,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            }));
    }

    /// <summary>
    /// Takes a place among the images of a person, waiting in their line when they have none free.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="photo">Whether it is a profile photo.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The place, to be released when the image is done.</returns>
    /// <exception cref="ImageProcessingException">The person's line is full or the wait was too long.</exception>
    public async ValueTask<RateLimitLease> AcquireAsync(Guid person, bool photo, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(PersonWait);
        RateLimitLease lease;
        try
        {
            lease = await _limiter.AcquireAsync((person, photo), 1, waiting.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ImageProcessingException("The person's images waited too long.", exception) { Busy = true };
        }

        if (!lease.IsAcquired)
        {
            lease.Dispose();
            throw new ImageProcessingException("The person has too many images waiting.") { Busy = true };
        }

        return lease;
    }

    /// <inheritdoc />
    public void Dispose() => _limiter.Dispose();
}
