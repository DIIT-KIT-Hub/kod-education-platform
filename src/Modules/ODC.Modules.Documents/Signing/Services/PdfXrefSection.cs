namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One cross-reference section of a PDF (ISO 32000-2 §7.5.4–7.5.8): a table with its trailer, or a cross-reference
/// stream whose dictionary is the trailer. A section lists every number at most once: its subsections may not overlap.
/// The section keeps no entries of its own (review R3-Q01): each row goes to the reader's sink as it is read, so the
/// memory a file costs is that of its distinct numbers, never that of every section at once.
/// <para>
/// Object 0 heads the list of free objects and is never in use, and no subsection of a table begins at 1 with a free
/// entry before one in use (review R6-Z01): pdf.js gives up a table with the first and counts the entries of the second
/// from 0 (a mistake of old writers it corrects), and either way rebuilds the cross-reference from the text of the file.
/// </para>
/// </summary>
internal sealed class PdfXrefSection
{
    /// <summary>
    /// Gets the offset of the section: its <c>xref</c> keyword, or the header of its cross-reference stream.
    /// </summary>
    public required int Offset { get; init; }

    /// <summary>
    /// Gets the trailer: the dictionary after <c>trailer</c>, or the stream's dictionary.
    /// </summary>
    public required PdfValue Trailer { get; init; }

    /// <summary>
    /// Gets the number of the cross-reference stream, or -1 for a table.
    /// </summary>
    public int StreamNumber { get; init; } = -1;

    /// <summary>
    /// Gets the offset of a table's keyword <c>trailer</c>, or -1 for a cross-reference stream.
    /// </summary>
    public int TrailerOffset { get; init; } = -1;

    /// <summary>
    /// Gets the offset of the previous section (<c>/Prev</c>), or <see langword="null"/>.
    /// </summary>
    public long? Previous => Trailer["Prev"] is { } previous
        ? previous.TryInteger(out var offset) ? offset : throw PdfStructureException.Malformed("/Prev is no integer.")
        : null;

    /// <summary>
    /// Reads a cross-reference table: the subsections after <c>xref</c>, then <c>trailer</c> and its dictionary.
    /// </summary>
    /// <param name="parser">The parser, right after the keyword <c>xref</c>.</param>
    /// <param name="offset">The offset of the keyword.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="sink">Receives every entry with its number, in the order of the section.</param>
    /// <returns>The section.</returns>
    public static PdfXrefSection ReadTable(PdfParser parser, int offset, PdfBudget budget, Action<int, PdfXrefEntry> sink)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(sink);
        var ranges = new Subsections(budget);
        while (!parser.TryReadKeyword("trailer"u8))
        {
            budget.Step();
            var first = parser.ReadInteger();
            var count = parser.ReadInteger();
            if (first < 0 || count < 0 || first + count > int.MaxValue)
            {
                throw PdfStructureException.Malformed("A cross-reference subsection is out of range.");
            }

            ranges.Add(first, count);
            var shifted = false;
            for (var k = 0; k < count; k++)
            {
                budget.XrefEntry();
                var position = parser.ReadInteger();
                var generation = parser.ReadInteger();
                if (position is < 0 or > int.MaxValue || generation is < 0 or > ushort.MaxValue)
                {
                    throw PdfStructureException.Malformed("A cross-reference entry is out of range.");
                }

                var entry = parser.TryReadKeyword("n"u8)
                    ? PdfXrefEntry.InFile((int)position, (int)generation)
                    : parser.TryReadKeyword("f"u8) ? PdfXrefEntry.Free((int)position, (int)generation) : throw PdfStructureException.Malformed("A cross-reference entry is neither n nor f.");
                shifted |= first == 1 && k == 0 && !entry.InUse;
                if (entry.InUse && (shifted || first + k == 0))
                {
                    throw PdfStructureException.Malformed("A cross-reference table lists object 0 in use, or begins at 1 with a free entry: viewers count its entries differently.");
                }

                sink((int)(first + k), entry);
            }
        }

        ranges.CheckDisjoint();
        var keyword = parser.Position - "trailer".Length;
        var trailer = parser.ReadValue(build: true);
        if (!trailer.IsDictionary)
        {
            throw PdfStructureException.Malformed("The trailer is no dictionary.");
        }

        // pdf.js reads two tokens after the dictionary with it (review R6-A01).
        parser.CheckReadAhead(2);
        return new PdfXrefSection { Offset = offset, Trailer = trailer, TrailerOffset = keyword };
    }

    /// <summary>
    /// Reads the entries of a cross-reference stream (<c>/W</c>, <c>/Index</c> or <c>/Size</c>).
    /// </summary>
    /// <param name="offset">The offset of the stream's header.</param>
    /// <param name="number">The stream's object number.</param>
    /// <param name="dictionary">The stream's dictionary.</param>
    /// <param name="data">The decoded data.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="sink">Receives every entry with its number, in the order of the section.</param>
    /// <returns>The section.</returns>
    public static PdfXrefSection ReadStream(int offset, int number, PdfValue dictionary, byte[] data, PdfBudget budget, Action<int, PdfXrefEntry> sink)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(sink);
        if (Integers(dictionary["W"]) is not [var w0, var w1, var w2] || w0 is < 0 or > 4 || w1 is < 0 or > 8 || w2 is < 0 or > 4 || w0 + w1 + w2 == 0)
        {
            throw PdfStructureException.Malformed("A cross-reference stream has no valid /W.");
        }

        var index = dictionary["Index"] is { } given
            ? Integers(given)
            : dictionary["Size"] is { } size && size.TryInteger(out var count) ? [0, count] : null;
        if (index is null || index.Count % 2 != 0)
        {
            throw PdfStructureException.Malformed("A cross-reference stream has no valid /Index or /Size.");
        }

        var width = (int)(w0 + w1 + w2);
        var rows = 0L;
        var ranges = new Subsections(budget);
        for (var pair = 0; pair < index.Count; pair += 2)
        {
            budget.Step();
            var (first, length) = (index[pair], index[pair + 1]);
            if (first < 0 || length < 0 || first + length > int.MaxValue || (rows + length) * width > data.Length)
            {
                throw PdfStructureException.Malformed("A cross-reference stream is shorter than its /Index.");
            }

            ranges.Add(first, length);
            for (var k = 0L; k < length; k++, rows++)
            {
                budget.XrefEntry();
                var at = (int)(rows * width);
                var type = w0 == 0 ? 1 : Field(data, at, (int)w0);
                var second = Field(data, at + (int)w0, (int)w1);
                var third = Field(data, at + (int)(w0 + w1), (int)w2);
                if (second is < 0 or > int.MaxValue || third > ushort.MaxValue)
                {
                    throw PdfStructureException.Malformed("A cross-reference stream entry is out of range.");
                }

                var entry = type switch
                {
                    0 => PdfXrefEntry.Free((int)second, (int)third),
                    1 => PdfXrefEntry.InFile((int)second, (int)third),
                    2 => PdfXrefEntry.Compressed((int)second, (int)third),
                    _ => throw PdfStructureException.Malformed("A cross-reference stream entry of an unknown type."),
                };
                if (entry.InUse && first + k == 0)
                {
                    throw PdfStructureException.Malformed("A cross-reference stream lists object 0 in use.");
                }

                sink((int)(first + k), entry);
            }
        }

        ranges.CheckDisjoint();
        return new PdfXrefSection { Offset = offset, Trailer = dictionary, StreamNumber = number };
    }

    /// <summary>
    /// Reads the integers of an array.
    /// </summary>
    /// <param name="value">The array.</param>
    /// <returns>The integers, or <see langword="null"/> when it is no array of integers.</returns>
    private static List<long>? Integers(PdfValue? value)
    {
        if (value is not { IsArray: true })
        {
            return null;
        }

        var numbers = new List<long>(value.Items.Count);
        foreach (var item in value.Items)
        {
            if (!item.TryInteger(out var number))
            {
                return null;
            }

            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>
    /// Reads a big-endian field of a cross-reference stream row.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <param name="at">The first byte.</param>
    /// <param name="width">The width in bytes.</param>
    /// <returns>The value.</returns>
    private static long Field(byte[] data, int at, int width)
    {
        long value = 0;
        for (var i = 0; i < width; i++)
        {
            value = (value << 8) | data[at + i];
        }

        return value;
    }

    /// <summary>
    /// The subsections of one section: a number listed twice would make the section ambiguous, so two subsections may
    /// not overlap. Kept as ranges (one per subsection), never as a set of every number, and compared once the section
    /// is read (sorted: no quadratic work however many subsections an input writes).
    /// </summary>
    /// <param name="budget">The budget of the check.</param>
    private sealed class Subsections(PdfBudget budget)
    {
        /// <summary>
        /// The non-empty subsections: first number and count.
        /// </summary>
        private readonly List<(long First, long Count)> _ranges = [];

        /// <summary>
        /// How many entries the section lists so far.
        /// </summary>
        private long _entries;

        /// <summary>
        /// Adds a subsection; refuses a section that lists more entries than a file may have objects.
        /// </summary>
        /// <param name="first">The first number.</param>
        /// <param name="count">How many numbers follow it.</param>
        public void Add(long first, long count)
        {
            _entries += count;
            if (_entries > budget.Limits.MaxObjects)
            {
                throw PdfStructureException.Limit("A cross-reference section lists too many objects.");
            }

            if (count > 0)
            {
                _ranges.Add((first, count));
            }
        }

        /// <summary>
        /// Refuses a section whose subsections overlap.
        /// </summary>
        public void CheckDisjoint()
        {
            if (_ranges.Count < 2)
            {
                return;
            }

            _ranges.Sort(static (a, b) => a.First.CompareTo(b.First));
            for (var i = 1; i < _ranges.Count; i++)
            {
                if (_ranges[i - 1].First + _ranges[i - 1].Count > _ranges[i].First)
                {
                    throw PdfStructureException.Malformed("A cross-reference section lists an object twice.");
                }
            }
        }
    }
}
