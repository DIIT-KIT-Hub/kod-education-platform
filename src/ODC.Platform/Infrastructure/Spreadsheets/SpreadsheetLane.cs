namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// The lane of the server in which uploaded spreadsheets are read (audit WEB-01): few at once whatever the number of
/// people importing, so the reading, which works through a file without a pause, never takes the processors the sign-in,
/// the signing and the chats of every organization run on. An import that gets no turn in time is refused for now.
/// </summary>
/// <param name="places">How many files are read at once.</param>
/// <param name="wait">How long an import waits for its turn.</param>
public sealed class SpreadsheetLane(int places, TimeSpan wait) : IDisposable
{
    /// <summary>
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _lane = new(places, places);

    /// <summary>
    /// Initializes a new instance of the <see cref="SpreadsheetLane"/> class: two files at once at most (one on a server
    /// with fewer than four processors), ten seconds of waiting.
    /// </summary>
    public SpreadsheetLane()
        : this(Environment.ProcessorCount >= 4 ? 2 : 1, TimeSpan.FromSeconds(10))
    {
    }

    /// <summary>
    /// Runs the reading of a file in its turn.
    /// </summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="read">Reads the file.</param>
    /// <param name="cancellationToken">Stops the waiting.</param>
    /// <returns>Whether a turn came in time, and what was read.</returns>
    public async Task<(bool Entered, T? Result)> RunAsync<T>(Func<T> read, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);
        if (!await _lane.WaitAsync(wait, cancellationToken))
        {
            return (false, null);
        }

        try
        {
            return (true, read());
        }
        finally
        {
            _lane.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();
}
