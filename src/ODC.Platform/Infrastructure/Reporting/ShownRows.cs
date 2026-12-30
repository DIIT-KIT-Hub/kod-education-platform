using System.Collections;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The rows of a table with some of its columns alone, each made as it is read.
/// </summary>
/// <param name="rows">The whole rows.</param>
/// <param name="columns">The indexes of the columns that are shown.</param>
internal sealed class ShownRows(IReadOnlyList<IReadOnlyList<object?>> rows, IReadOnlyList<int> columns) : IReadOnlyList<IReadOnlyList<object?>>
{
    /// <inheritdoc />
    public int Count => rows.Count;

    /// <inheritdoc />
    public IReadOnlyList<object?> this[int index] => [.. columns.Select(column => ReportCells.At(rows[index], column))];

    /// <inheritdoc />
    public IEnumerator<IReadOnlyList<object?>> GetEnumerator() => Enumerable.Range(0, Count).Select(index => this[index]).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
