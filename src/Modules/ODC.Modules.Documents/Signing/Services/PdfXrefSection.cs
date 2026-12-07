namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One cross-reference section of a PDF (ISO 32000-2 §7.5.4–7.5.8): a table with its trailer, or a cross-reference
/// stream whose dictionary is the trailer. A section lists every number at most once.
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
    /// Gets the entries by object number, in the order of the section.
    /// </summary>
    public Dictionary<int, PdfXrefEntry> Entries { get; } = [];

    /// <summary>
    /// Gets the number of the cross-reference stream, or -1 for a table.
    /// </summary>
    public int StreamNumber { get; init; } = -1;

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
    /// <returns>The section.</returns>
    public static PdfXrefSection ReadTable(PdfParser parser, int offset, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(budget);
        var entries = new List<(int, PdfXrefEntry)>();
        while (!parser.TryReadKeyword("trailer"u8))
        {
            var first = parser.ReadInteger();
            var count = parser.ReadInteger();
            if (first < 0 || count < 0 || first + count > int.MaxValue)
            {
                throw PdfStructureException.Malformed("A cross-reference subsection is out of range.");
            }

            for (var k = 0; k < count; k++)
            {
                budget.Step();
                if (entries.Count >= budget.Limits.MaxObjects)
                {
                    throw PdfStructureException.Limit("A cross-reference section lists too many objects.");
                }

                var position = parser.ReadInteger();
                var generation = parser.ReadInteger();
                if (position is < 0 or > int.MaxValue || generation is < 0 or > ushort.MaxValue)
                {
                    throw PdfStructureException.Malformed("A cross-reference entry is out of range.");
                }

                var entry = parser.TryReadKeyword("n"u8)
                    ? PdfXrefEntry.InFile(position, (int)generation)
                    : parser.TryReadKeyword("f"u8) ? PdfXrefEntry.Free((int)generation) : throw PdfStructureException.Malformed("A cross-reference entry is neither n nor f.");
                entries.Add(((int)(first + k), entry));
            }
        }

        var trailer = parser.ReadValue(build: true);
        if (!trailer.IsDictionary)
        {
            throw PdfStructureException.Malformed("The trailer is no dictionary.");
        }

        return With(new PdfXrefSection { Offset = offset, Trailer = trailer }, entries, budget);
    }

    /// <summary>
    /// Reads the entries of a cross-reference stream (<c>/W</c>, <c>/Index</c> or <c>/Size</c>).
    /// </summary>
    /// <param name="offset">The offset of the stream's header.</param>
    /// <param name="number">The stream's object number.</param>
    /// <param name="dictionary">The stream's dictionary.</param>
    /// <param name="data">The decoded data.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The section.</returns>
    public static PdfXrefSection ReadStream(int offset, int number, PdfValue dictionary, byte[] data, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(budget);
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
        var entries = new List<(int, PdfXrefEntry)>();
        for (var pair = 0; pair < index.Count; pair += 2)
        {
            var (first, length) = (index[pair], index[pair + 1]);
            if (first < 0 || length < 0 || first + length > int.MaxValue || (rows + length) * width > data.Length)
            {
                throw PdfStructureException.Malformed("A cross-reference stream is shorter than its /Index.");
            }

            for (var k = 0L; k < length; k++, rows++)
            {
                budget.Step();
                if (entries.Count >= budget.Limits.MaxObjects)
                {
                    throw PdfStructureException.Limit("A cross-reference section lists too many objects.");
                }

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
                    0 => PdfXrefEntry.Free((int)third),
                    1 => PdfXrefEntry.InFile(second, (int)third),
                    2 => PdfXrefEntry.Compressed((int)second, (int)third),
                    _ => throw PdfStructureException.Malformed("A cross-reference stream entry of an unknown type."),
                };
                entries.Add(((int)(first + k), entry));
            }
        }

        return With(new PdfXrefSection { Offset = offset, Trailer = dictionary, StreamNumber = number }, entries, budget);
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
    /// Fills a section with its entries; a number listed twice makes the section ambiguous and is refused.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="entries">The entries in order.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The same section, filled.</returns>
    private static PdfXrefSection With(PdfXrefSection section, List<(int Number, PdfXrefEntry Entry)> entries, PdfBudget budget)
    {
        if (entries.Count > budget.Limits.MaxObjects)
        {
            throw PdfStructureException.Limit("A cross-reference section lists too many objects.");
        }

        foreach (var (number, entry) in entries)
        {
            if (!section.Entries.TryAdd(number, entry))
            {
                throw PdfStructureException.Malformed("A cross-reference section lists an object twice.");
            }
        }

        return section;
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
}
