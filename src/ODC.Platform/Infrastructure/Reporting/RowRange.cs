using System.Collections;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Some rows of a list one after another: what one of its files or sheets holds.
/// </summary>
/// <param name="rows">The rows of the list.</param>
/// <param name="first">The number of the first one, from zero.</param>
/// <param name="count">How many there are.</param>
internal sealed class RowRange(IReadOnlyList<IReadOnlyList<object?>> rows, int first, int count) : IReadOnlyList<IReadOnlyList<object?>>
{
    /// <inheritdoc />
    public int Count => count;

    /// <inheritdoc />
    public IReadOnlyList<object?> this[int index] => rows[first + index];

    /// <summary>
    /// Divides a list.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="most">The most rows of a part.</param>
    /// <returns>The parts; one even of an empty list.</returns>
    public static IReadOnlyList<IReadOnlyList<IReadOnlyList<object?>>> Divide(IReadOnlyList<IReadOnlyList<object?>> rows, int most)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count <= most)
        {
            return [rows];
        }

        List<IReadOnlyList<IReadOnlyList<object?>>> parts = [];
        for (long first = 0; first < rows.Count; first += most)
        {
            parts.Add(new RowRange(rows, (int)first, (int)Math.Min(most, rows.Count - first)));
        }

        return parts;
    }

    /// <inheritdoc />
    public IEnumerator<IReadOnlyList<object?>> GetEnumerator() => Enumerable.Range(0, count).Select(index => this[index]).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
