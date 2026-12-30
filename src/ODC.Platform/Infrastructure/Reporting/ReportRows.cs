using System.Collections;
using System.Text;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The rows of a list on their way from the database to the file. A short list stays in the memory; a longer one is written
/// to a <see cref="ReportSpool"/> block by block, so a list of any length takes the memory of a few thousand rows. It is read
/// in order, or by a number: one block at a time is kept unpacked.
/// </summary>
public sealed class ReportRows : IReadOnlyList<IReadOnlyList<object?>>, IDisposable
{
    /// <summary>
    /// How many rows stay in the memory before the first of them go to the disk.
    /// </summary>
    internal const int Kept = 5_000;

    /// <summary>
    /// How many rows a block has.
    /// </summary>
    internal const int BlockRows = 500;

    /// <summary>
    /// Makes a spool.
    /// </summary>
    private readonly Func<ReportSpool> _open;

    /// <summary>
    /// The rows that are not on the disk: all of a short list, the last ones of a long one.
    /// </summary>
    private readonly List<IReadOnlyList<object?>> _last = [];

    /// <summary>
    /// The rows on the disk.
    /// </summary>
    private ReportSpool? _spool;

    /// <summary>
    /// The block read last.
    /// </summary>
    private (int Index, IReadOnlyList<object?>[] Rows) _read = (-1, []);

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportRows"/> class.
    /// </summary>
    /// <param name="open">Makes a spool.</param>
    internal ReportRows(Func<ReportSpool> open) => _open = open;

    /// <summary>
    /// What a value is, before it in a block.
    /// </summary>
    private enum Mark : byte
    {
        /// <summary>
        /// Nothing.
        /// </summary>
        Null,

        /// <summary>
        /// A text.
        /// </summary>
        Text,

        /// <summary>
        /// A whole number.
        /// </summary>
        Whole,

        /// <summary>
        /// A large whole number.
        /// </summary>
        Long,

        /// <summary>
        /// A sum.
        /// </summary>
        Decimal,

        /// <summary>
        /// A fraction.
        /// </summary>
        Fraction,

        /// <summary>
        /// A day.
        /// </summary>
        Day,

        /// <summary>
        /// A moment.
        /// </summary>
        Moment,
    }

    /// <inheritdoc />
    public int Count => (Spooled * BlockRows) + _last.Count;

    /// <summary>
    /// Gets how many blocks are on the disk.
    /// </summary>
    internal int Spooled => _spool?.Count ?? 0;

    /// <inheritdoc />
    public IReadOnlyList<object?> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            var block = index / BlockRows;
            if (block >= Spooled)
            {
                return _last[index - (Spooled * BlockRows)];
            }

            if (_read.Index != block)
            {
                _read = (block, Unpack(_spool!.Read(block)));
            }

            return _read.Rows[index % BlockRows];
        }
    }

    /// <summary>
    /// Adds a row.
    /// </summary>
    /// <param name="row">A value per column: <see langword="null"/>, a text, a number, a day or a moment.</param>
    public void Add(IReadOnlyList<object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _last.Add(row);
        if (_last.Count < (_spool is null ? Kept : BlockRows))
        {
            return;
        }

        _spool ??= _open();
        foreach (var block in _last.Chunk(BlockRows))
        {
            _spool.Add(Pack(block));
        }

        _last.Clear();
    }

    /// <summary>
    /// Forgets every row: a read made again after a lost connection begins with none.
    /// </summary>
    public void Clear()
    {
        _last.Clear();
        _spool?.Dispose();
        _spool = null;
        _read = (-1, []);
    }

    /// <inheritdoc />
    public IEnumerator<IReadOnlyList<object?>> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public void Dispose() => _spool?.Dispose();

    /// <summary>
    /// Writes the rows of a block.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Pack(IReadOnlyList<object?>[] rows)
    {
        using var content = new MemoryStream();
        using (var writer = new BinaryWriter(content, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write7BitEncodedInt(rows.Length);
            foreach (var row in rows)
            {
                writer.Write7BitEncodedInt(row.Count);
                foreach (var value in row)
                {
                    Write(writer, value);
                }
            }
        }

        return content.ToArray();
    }

    /// <summary>
    /// Reads the rows of a block.
    /// </summary>
    /// <param name="content">The bytes.</param>
    /// <returns>The rows.</returns>
    private static IReadOnlyList<object?>[] Unpack(byte[] content)
    {
        using var reader = new BinaryReader(new MemoryStream(content), Encoding.UTF8);
        var rows = new IReadOnlyList<object?>[reader.Read7BitEncodedInt()];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = new object?[reader.Read7BitEncodedInt()];
            for (var k = 0; k < row.Length; k++)
            {
                row[k] = Read(reader);
            }

            rows[i] = row;
        }

        return rows;
    }

    /// <summary>
    /// Writes a value with what it is.
    /// </summary>
    /// <param name="writer">The block.</param>
    /// <param name="value">The value.</param>
    private static void Write(BinaryWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.Write((byte)Mark.Null);
                break;
            case string text:
                writer.Write((byte)Mark.Text);
                writer.Write(text);
                break;
            case int number:
                writer.Write((byte)Mark.Whole);
                writer.Write(number);
                break;
            case long number:
                writer.Write((byte)Mark.Long);
                writer.Write(number);
                break;
            case decimal amount:
                writer.Write((byte)Mark.Decimal);
                writer.Write(amount);
                break;
            case double fraction:
                writer.Write((byte)Mark.Fraction);
                writer.Write(fraction);
                break;
            case DateOnly day:
                writer.Write((byte)Mark.Day);
                writer.Write(day.DayNumber);
                break;
            case DateTimeOffset moment:
                writer.Write((byte)Mark.Moment);
                writer.Write(moment.UtcTicks);
                break;
            default:
                throw new NotSupportedException($"A report shows no {value.GetType().Name}.");
        }
    }

    /// <summary>
    /// Reads a value.
    /// </summary>
    /// <param name="reader">The block.</param>
    /// <returns>The value.</returns>
    private static object? Read(BinaryReader reader) => (Mark)reader.ReadByte() switch
    {
        Mark.Null => null,
        Mark.Text => reader.ReadString(),
        Mark.Whole => reader.ReadInt32(),
        Mark.Long => reader.ReadInt64(),
        Mark.Decimal => reader.ReadDecimal(),
        Mark.Fraction => reader.ReadDouble(),
        Mark.Day => DateOnly.FromDayNumber(reader.ReadInt32()),
        Mark.Moment => new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero),
        _ => throw new InvalidDataException("The block holds no such value."),
    };
}
