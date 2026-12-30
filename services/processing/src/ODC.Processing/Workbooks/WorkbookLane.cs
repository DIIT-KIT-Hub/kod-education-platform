using ODC.Processing.Core.Lanes;
using ODC.Processing.Core.Workbooks;
using ODC.Processing.Options;

namespace ODC.Processing.Workbooks;

/// <summary>
/// Reads uploaded tables one at a time: the reading takes a processor and up to some 300 MB for its seconds.
/// </summary>
/// <param name="options">The settings.</param>
internal sealed class WorkbookLane(WorkbookOptions options) : IDisposable
{
    /// <summary>
    /// How long a table waits for its turn.
    /// </summary>
    private static readonly TimeSpan QueueWait = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The turns.
    /// </summary>
    private readonly WorkLane _lane = new(1, options.Waiting, QueueWait);

    /// <summary>
    /// Reads a table once it has its turn.
    /// </summary>
    /// <param name="body">The file, not read yet.</param>
    /// <param name="length">Its declared length.</param>
    /// <param name="kind">How it is written.</param>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <param name="cancellationToken">Ends the waiting and the upload; a reading that began goes on to its end.</param>
    /// <returns>What became of it, or <see langword="null"/> when no turn came.</returns>
    public async Task<TableOutcome?> ReadAsync(Stream body, long length, TableKind kind, int maxRows, int maxColumns, CancellationToken cancellationToken)
    {
        using var turn = await _lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return null;
        }

        var file = new byte[length];
        await body.ReadExactlyAsync(file, cancellationToken);
        return await Task.Run(
            () =>
            {
                using var content = new MemoryStream(file, writable: false);
                return TableReader.Read(content, kind, maxRows, maxColumns);
            },
            CancellationToken.None);
    }

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();
}
