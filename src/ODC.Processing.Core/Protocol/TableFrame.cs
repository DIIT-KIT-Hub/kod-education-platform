using System.Buffers.Binary;
using System.Text;
using ODC.Processing.Core.Workbooks;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The answer with the rows of a table, as bytes: the four letters <c>ODCW</c>, then three big-endian 32-bit numbers — the
/// version of the format (1), the number of the first row in the file and how many rows there are —, then the rows: how many
/// cells each has and every cell as its length in bytes and its text in UTF-8. Nothing follows the last one.
/// </summary>
public static class TableFrame
{
    /// <summary>
    /// The media type of the answer.
    /// </summary>
    public const string ContentType = "application/vnd.odc.table";

    /// <summary>
    /// The length of what stands before the rows.
    /// </summary>
    public const int HeaderLength = 16;

    /// <summary>
    /// The version of the format.
    /// </summary>
    private const uint Version = 1;

    /// <summary>
    /// The length of a number.
    /// </summary>
    private const int NumberLength = sizeof(int);

    /// <summary>
    /// UTF-8 that refuses anything else.
    /// </summary>
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The largest answer: every row and cell with its length, and as many characters as a table may hold, three bytes each.
    /// </summary>
    /// <param name="maxRows">The most rows.</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The size in bytes.</returns>
    public static long MaxLength(int maxRows, int maxColumns)
        => HeaderLength + ((long)NumberLength * maxRows * (maxColumns + 1)) + (3L * TableBudget.MaxCharacters);

    /// <summary>
    /// Writes a table.
    /// </summary>
    /// <param name="table">The rows.</param>
    /// <returns>The answer.</returns>
    public static byte[] Write(TableRows table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var length = HeaderLength + table.Rows.Sum(static row => NumberLength + row.Sum(static text => NumberLength + Strict.GetByteCount(text)));
        var frame = new byte[length];
        var span = frame.AsSpan();
        "ODCW"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], Version);
        BinaryPrimitives.WriteInt32BigEndian(span[8..], table.FirstRow);
        BinaryPrimitives.WriteInt32BigEndian(span[12..], table.Rows.Count);
        span = span[HeaderLength..];
        foreach (var row in table.Rows)
        {
            BinaryPrimitives.WriteInt32BigEndian(span, row.Count);
            span = span[NumberLength..];
            foreach (var text in row)
            {
                var written = Strict.GetBytes(text, span[NumberLength..]);
                BinaryPrimitives.WriteInt32BigEndian(span, written);
                span = span[(NumberLength + written)..];
            }
        }

        return frame;
    }

    /// <summary>
    /// Reads a table.
    /// </summary>
    /// <param name="frame">The answer.</param>
    /// <param name="maxRows">The most rows asked for.</param>
    /// <param name="maxColumns">The most columns asked for.</param>
    /// <returns>The rows, or <see langword="null"/> when the answer is not exactly in this format or names more of them.</returns>
    public static TableRows? Read(ReadOnlySpan<byte> frame, int maxRows, int maxColumns)
    {
        if (frame.Length < HeaderLength || !frame.StartsWith("ODCW"u8) || BinaryPrimitives.ReadUInt32BigEndian(frame[4..]) != Version)
        {
            return null;
        }

        var firstRow = BinaryPrimitives.ReadInt32BigEndian(frame[8..]);
        var count = BinaryPrimitives.ReadInt32BigEndian(frame[12..]);
        if (count < 0 || count > maxRows)
        {
            return null;
        }

        var rest = frame[HeaderLength..];
        var rows = new List<IReadOnlyList<string>>(count);
        for (var row = 0; row < count; row++)
        {
            if (ReadRow(ref rest, maxColumns) is not { } cells)
            {
                return null;
            }

            rows.Add(cells);
        }

        return rest.IsEmpty ? new TableRows(firstRow, rows) : null;
    }

    /// <summary>
    /// Reads a row.
    /// </summary>
    /// <param name="rest">What is left of the answer; the row is taken from it.</param>
    /// <param name="maxColumns">The most cells.</param>
    /// <returns>The cells, or <see langword="null"/> when this is no row.</returns>
    private static string[]? ReadRow(ref ReadOnlySpan<byte> rest, int maxColumns)
    {
        if (!TryReadNumber(ref rest, out var count) || count > maxColumns)
        {
            return null;
        }

        var cells = new string[count];
        for (var i = 0; i < count; i++)
        {
            if (!TryReadNumber(ref rest, out var length) || length > rest.Length)
            {
                return null;
            }

            try
            {
                cells[i] = Strict.GetString(rest[..length]);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }

            rest = rest[length..];
        }

        return cells;
    }

    /// <summary>
    /// Reads a number.
    /// </summary>
    /// <param name="rest">What is left of the answer; the number is taken from it.</param>
    /// <param name="number">The number.</param>
    /// <returns>Whether there is one and it is not negative.</returns>
    private static bool TryReadNumber(ref ReadOnlySpan<byte> rest, out int number)
    {
        number = -1;
        if (rest.Length < NumberLength)
        {
            return false;
        }

        number = BinaryPrimitives.ReadInt32BigEndian(rest);
        rest = rest[NumberLength..];
        return number >= 0;
    }
}
