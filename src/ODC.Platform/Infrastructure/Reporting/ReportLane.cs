using ODC.Processing.Core.Lanes;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The lane of this process in which files are made: laying out a register takes a processor for seconds, so a few files are
/// written at once and the sign-in, the signing and the chats keep the other processors.
/// </summary>
/// <param name="places">How many files are written at once.</param>
/// <param name="waiting">How many more may wait.</param>
/// <param name="wait">How long each of them waits.</param>
internal sealed class ReportLane(int places, int waiting, TimeSpan wait) : IDisposable
{
    /// <summary>
    /// The most files written at once, however many processors there are.
    /// </summary>
    private const int MostPlaces = 8;

    /// <summary>
    /// The turns.
    /// </summary>
    private readonly WorkLane _turns = new(places, waiting, wait);

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportLane"/> class: half the processors, one at least and eight at most,
    /// and ten seconds of waiting.
    /// </summary>
    public ReportLane()
        : this(Math.Clamp(Environment.ProcessorCount / 2, 1, MostPlaces), 32, TimeSpan.FromSeconds(10))
    {
    }

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">Gives the place in the line up.</param>
    /// <returns>The turn (dispose it to give it back), or <see langword="null"/> when none came in time.</returns>
    public Task<IDisposable?> EnterAsync(CancellationToken cancellationToken) => _turns.EnterAsync(cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _turns.Dispose();
}
