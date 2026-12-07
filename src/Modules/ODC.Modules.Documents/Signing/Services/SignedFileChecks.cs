using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which saves of the file signing tool hold their files in memory, verify and store them:
/// at most <see cref="SignedFilesOptions.ConcurrentChecks"/> at once, whatever the number of people who save, so the
/// memory the tool takes is bounded and its checks never crowd out the signing of documents (review R3-T03). A save
/// that does not get its turn within <see cref="SignedFilesOptions.CheckWaitSeconds"/> is refused for now.
/// </summary>
internal sealed class SignedFileChecks : IDisposable
{
    /// <summary>
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _lane;

    /// <summary>
    /// How long a save waits for its turn.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFileChecks"/> class.
    /// </summary>
    /// <param name="options">The signing settings.</param>
    public SignedFileChecks(IOptions<SigningOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var settings = options.Value.SignedFiles;
        _lane = new SemaphoreSlim(settings.ConcurrentChecks, settings.ConcurrentChecks);
        _wait = TimeSpan.FromSeconds(settings.CheckWaitSeconds);
    }

    /// <summary>
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free => _lane.CurrentCount;

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The turn (dispose it to give it back), or <see langword="null"/> when none came in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
        => await _lane.WaitAsync(_wait, cancellationToken) ? new Turn(_lane) : null;

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// A turn of the lane, given back once.
    /// </summary>
    /// <param name="lane">The lane.</param>
    private sealed class Turn(SemaphoreSlim lane) : IDisposable
    {
        /// <summary>
        /// Whether it was given back.
        /// </summary>
        private int _released;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                lane.Release();
            }
        }
    }
}
