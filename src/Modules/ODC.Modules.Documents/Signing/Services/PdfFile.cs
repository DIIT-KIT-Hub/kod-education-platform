namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A PDF up to a length (the signed version a signature follows) as a viewer reads it: through its cross-reference
/// sections, from the last <c>startxref</c> along <c>/Prev</c>, the newest entry of a number winning — never by
/// searching the text, so a definition hidden in another stream's data or a second definition the cross-reference does
/// not list counts for nothing (review R3-T01). Objects are read when asked for; <see cref="IsReferenced"/> reads every
/// object in use once (each must stand where its entry says) for the numbers they refer to. No object may overlap
/// another: an entry that points inside an object another entry names (into one of its literal strings, say) is
/// refused, so nested objects cannot make the reading build the same bytes again and again (review R3-V01), and what a
/// reading builds is kept for the whole check (<see cref="PdfBudget.Objects"/>).
/// </summary>
internal sealed class PdfFile
{
    /// <summary>
    /// The whole file.
    /// </summary>
    private readonly byte[] _pdf;

    /// <summary>
    /// The budget of the check.
    /// </summary>
    private readonly PdfBudget _budget;

    /// <summary>
    /// The current entry of every number.
    /// </summary>
    private readonly Dictionary<int, PdfXrefEntry> _entries = [];

    /// <summary>
    /// The objects read so far.
    /// </summary>
    private readonly Dictionary<int, PdfObject> _objects = [];

    /// <summary>
    /// The object streams decoded for the objects read so far.
    /// </summary>
    private readonly Dictionary<int, PdfObjectStream> _streams = [];

    /// <summary>
    /// The trailers of the sections, newest first.
    /// </summary>
    private readonly List<PdfValue> _trailers = [];

    /// <summary>
    /// How often the objects in use refer to each number, once read.
    /// </summary>
    private Dictionary<int, int>? _references;

    /// <summary>
    /// The numbers the trailers refer to, once read.
    /// </summary>
    private HashSet<int>? _trailerReferences;

    /// <summary>
    /// The offsets the entries of objects in the file name, in ascending order, once an object is read.
    /// </summary>
    private int[]? _offsets;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfFile"/> class.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="length">The length of the part read.</param>
    /// <param name="budget">The budget of the check.</param>
    private PdfFile(byte[] pdf, int length, PdfBudget budget)
    {
        _pdf = pdf;
        Length = length;
        _budget = budget;
    }

    /// <summary>
    /// Gets the length of the part read.
    /// </summary>
    public int Length { get; }

    /// <summary>
    /// Gets the offset the last <c>startxref</c> names: the newest cross-reference section.
    /// </summary>
    public long StartXref { get; private init; }

    /// <summary>
    /// Gets the newest trailer.
    /// </summary>
    public PdfValue Trailer => _trailers[0];

    /// <summary>
    /// Reads the cross-reference sections of the first <paramref name="length"/> bytes of a file.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="length">The length of the part to read.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The file.</returns>
    public static PdfFile Read(byte[] pdf, int length, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(budget);
        var keyword = pdf.AsSpan(0, length).LastIndexOf("startxref"u8);
        budget.Bytes(length - Math.Max(keyword, 0));
        if (keyword < 0)
        {
            throw PdfStructureException.Malformed("No startxref.");
        }

        var parser = new PdfParser(pdf, keyword + "startxref".Length, length, budget);
        var file = new PdfFile(pdf, length, budget) { StartXref = parser.ReadInteger() };
        var visited = new HashSet<long>();

        // Each section is merged as it is read, newest first, so an entry of an older section never replaces a newer
        // one and no section's entries stay in memory after it (review R3-Q01): the file costs its distinct numbers.
        for (long? next = file.StartXref; next is { } at;)
        {
            var section = file.SectionAt(at, visited);
            file.AddTrailer(section);

            // A hybrid file's table names a cross-reference stream whose entries come after the table's own.
            if (section.StreamNumber < 0 && section.Trailer["XRefStm"] is { } stream)
            {
                file.AddTrailer(stream.TryInteger(out var streamAt)
                    ? file.SectionAt(streamAt, visited, streamOnly: true)
                    : throw PdfStructureException.Malformed("/XRefStm is no integer."));
            }

            next = section.Previous;
        }

        return file;
    }

    /// <summary>
    /// Adds the numbers a built value refers to.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="references">The numbers.</param>
    public static void Collect(PdfValue value, HashSet<int> references)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(references);
        var pending = new Stack<PdfValue>();
        pending.Push(value);
        while (pending.TryPop(out var current))
        {
            switch (current.Kind)
            {
                case PdfValueKind.Reference:
                    references.Add(current.ObjectNumber);
                    break;
                case PdfValueKind.Array:
                    foreach (var item in current.Items)
                    {
                        pending.Push(item);
                    }

                    break;
                case PdfValueKind.Dictionary:
                    foreach (var item in current.Entries.Values)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Gets the current entry of an object in use.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The entry, or <see langword="null"/> when the number is free or unknown.</returns>
    public PdfXrefEntry? Entry(int number) => _entries.TryGetValue(number, out var entry) && entry.InUse ? entry : null;

    /// <summary>
    /// Tells whether an object number is in use.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether it is.</returns>
    public bool InUse(int number) => Entry(number) is not null;

    /// <summary>
    /// Reads the current definition of an object.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object, or <see langword="null"/> when the number is not in use.</returns>
    public PdfObject? Get(int number)
    {
        if (_objects.TryGetValue(number, out var known))
        {
            return known;
        }

        if (Entry(number) is not { } entry)
        {
            return null;
        }

        var found = entry.Type == 1
            ? ReadInFile(number, entry, build: true, references: null)
            : ObjectStream(entry.Value).Read(entry.Extra, build: true);
        if (found.Number != number)
        {
            throw PdfStructureException.Malformed("An object stream holds another object where the cross-reference points.");
        }

        _objects[number] = found;
        return found;
    }

    /// <summary>
    /// Follows a reference to the value it names; any other value stays as it is. A reference to a number not in use,
    /// or of another generation, is the null object.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value it names.</returns>
    public PdfValue? Resolve(PdfValue? value)
    {
        if (value is not { IsReference: true })
        {
            return value;
        }

        return Get(value.ObjectNumber) is { } found && found.Generation == value.Generation ? found.Value : PdfValue.Null;
    }

    /// <summary>
    /// Decodes the data of a stream object of the file or of an update that follows it (both lie in the same bytes),
    /// within the budget.
    /// </summary>
    /// <param name="stream">The stream object.</param>
    /// <returns>The decoded data.</returns>
    public byte[] Decode(PdfObject stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return stream.IsStream
            ? PdfStreams.Decode(_pdf, stream.DataStart, stream.DataLength, stream.Value, _budget)
            : throw PdfStructureException.Malformed("An object is no stream.");
    }

    /// <summary>
    /// Tells whether an object or a trailer of the file refers to a number: a viewer would follow that reference to
    /// a definition an update adds.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether one does.</returns>
    public bool IsReferenced(int number)
    {
        ScanReferences();
        return _references!.ContainsKey(number) || _trailerReferences!.Contains(number);
    }

    /// <summary>
    /// Tells how often the objects of the file refer to a number.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The count.</returns>
    public int ReferenceCount(int number)
    {
        ScanReferences();
        return _references!.GetValueOrDefault(number);
    }

    /// <summary>
    /// A stream length that must be written in the stream's dictionary (cross-reference streams).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private static long DirectLength(PdfValue? value)
        => value is not null && value.TryInteger(out var length) ? length : throw PdfStructureException.Malformed("A stream's /Length is no integer.");

    /// <summary>
    /// Keeps the trailer of a section that has one of its own: a table's, or a cross-reference stream's that names the
    /// root (a hybrid file's stream only adds entries), or the first section's in any case.
    /// </summary>
    /// <param name="section">The section, read.</param>
    private void AddTrailer(PdfXrefSection section)
    {
        if (section.StreamNumber < 0 || section.Trailer["Root"] is not null || _trailers.Count == 0)
        {
            _trailers.Add(section.Trailer);
        }
    }

    /// <summary>
    /// Takes an entry of a section read now: it becomes the number's entry unless a newer section already named it.
    /// The file may name at most <see cref="PdfLimits.MaxObjects"/> numbers in all its sections together.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="entry">The entry.</param>
    private void Merge(int number, PdfXrefEntry entry)
    {
        if (_entries.TryAdd(number, entry) && _entries.Count > _budget.Limits.MaxObjects)
        {
            throw PdfStructureException.Limit("The file has too many objects.");
        }
    }

    /// <summary>
    /// Reads every object in use, each where its entry says, and counts the numbers they refer to (the trailers'
    /// apart). Nothing is built: the scan costs time linear in the file and no memory per value.
    /// </summary>
    private void ScanReferences()
    {
        if (_references is not null)
        {
            return;
        }

        var trailers = new HashSet<int>();
        foreach (var trailer in _trailers)
        {
            Collect(trailer, trailers);
        }

        var counts = new Dictionary<int, int>();
        void Count(int number) => counts[number] = counts.GetValueOrDefault(number) + 1;
        var compressed = new Dictionary<int, List<(int Index, int Number)>>();
        foreach (var (number, entry) in _entries)
        {
            _budget.Step();
            if (entry.Type == 1)
            {
                ReadInFile(number, entry, build: false, Count);
            }
            else if (entry.Type == 2)
            {
                if (!compressed.TryGetValue(entry.Value, out var slots))
                {
                    compressed[entry.Value] = slots = [];
                }

                slots.Add((entry.Extra, number));
            }
        }

        foreach (var (container, slots) in compressed)
        {
            // Decoded once for the scan and let go: only the streams of the objects read later stay in memory.
            var stream = _streams.GetValueOrDefault(container) ?? OpenObjectStream(container);
            foreach (var (index, number) in slots)
            {
                if (stream.Read(index, build: false, Count).Number != number)
                {
                    throw PdfStructureException.Malformed("An object stream holds another object where the cross-reference points.");
                }
            }
        }

        _trailerReferences = trailers;
        _references = counts;
    }

    /// <summary>
    /// Reads a cross-reference section at an offset: a table, or a cross-reference stream.
    /// </summary>
    /// <param name="at">The offset.</param>
    /// <param name="visited">The offsets read so far (a loop of <c>/Prev</c> is refused).</param>
    /// <param name="streamOnly">Whether only a cross-reference stream may stand there.</param>
    /// <returns>The section.</returns>
    private PdfXrefSection SectionAt(long at, HashSet<long> visited, bool streamOnly = false)
    {
        if (at < 0 || at >= Length || !visited.Add(at))
        {
            throw PdfStructureException.Malformed("A cross-reference offset is outside the file or loops.");
        }

        if (visited.Count > _budget.Limits.MaxSections)
        {
            throw PdfStructureException.Limit("The file has too many cross-reference sections.");
        }

        var parser = At((int)at);
        var start = parser.Position;
        if (!streamOnly && parser.TryReadKeyword("xref"u8))
        {
            return PdfXrefSection.ReadTable(parser, start, _budget, Merge);
        }

        var stream = PdfObject.Read(parser, build: true, references: null, DirectLength);
        if (!stream.IsStream || stream.Type != "XRef")
        {
            throw PdfStructureException.Malformed("No cross-reference where startxref or /Prev points.");
        }

        var data = PdfStreams.Decode(_pdf, stream.DataStart, stream.DataLength, stream.Value, _budget);
        return PdfXrefSection.ReadStream(start, stream.Number, stream.Value, data, _budget, Merge);
    }

    /// <summary>
    /// Reads an object at the offset its entry names; the header must name the same number and generation.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="entry">Its entry.</param>
    /// <param name="build">Whether to build the value.</param>
    /// <param name="references">Called with the numbers it refers to.</param>
    /// <returns>The object.</returns>
    private PdfObject ReadInFile(int number, PdfXrefEntry entry, bool build, Action<int>? references)
    {
        if (entry.Value >= Length)
        {
            throw PdfStructureException.Malformed("A cross-reference entry points outside the file.");
        }

        var found = (build ? _budget.Objects.Find(_pdf, entry.Value, Length) : null)
            ?? PdfObject.Read(At(entry.Value), build, references, IndirectLength);
        if (found.Number != number || found.Generation != entry.Generation)
        {
            throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
        }

        CheckAlone(entry.Value, found.End);
        if (build)
        {
            _budget.Objects.Keep(_pdf, entry.Value, Length, found);
        }

        return found;
    }

    /// <summary>
    /// Refuses an object that holds where another entry points (review R3-V01): a cross-reference entry that points
    /// inside an object — into one of its literal strings, say — makes that string part of two objects, and a chain of
    /// such objects made the reading build the same bytes once per object. No writer lays objects over one another.
    /// </summary>
    /// <param name="offset">The offset the object's entry names.</param>
    /// <param name="end">The byte after the object as read.</param>
    private void CheckAlone(int offset, int end)
    {
        if (_offsets is null)
        {
            _offsets = [.. _entries.Values.Where(static e => e.Type == 1).Select(static e => e.Value)];
            Array.Sort(_offsets);
            _budget.Bytes(_offsets.Length);
        }

        // The first offset after the object's own.
        var next = Array.BinarySearch(_offsets, offset + 1);
        next = next < 0 ? ~next : next;
        if (next < _offsets.Length && _offsets[next] < end)
        {
            throw PdfStructureException.Malformed("A cross-reference entry points inside another object.");
        }
    }

    /// <summary>
    /// Gets a decoded object stream, kept for later reads.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <returns>The object stream.</returns>
    private PdfObjectStream ObjectStream(int container)
    {
        if (!_streams.TryGetValue(container, out var stream))
        {
            _streams[container] = stream = OpenObjectStream(container);
        }

        return stream;
    }

    /// <summary>
    /// Decodes an object stream, which must stand in the file itself.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <returns>The object stream.</returns>
    private PdfObjectStream OpenObjectStream(int container)
    {
        if (Entry(container) is not { Type: 1 } entry)
        {
            throw PdfStructureException.Malformed("An object stream is not in the file.");
        }

        var kept = _budget.Objects.FindStream(_pdf, entry.Value, Length);
        var found = kept?.Container ?? PdfObject.Read(At(entry.Value), build: true, references: null, DirectOrInFileLength);
        if (found.Number != container || found.Generation != entry.Generation)
        {
            throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
        }

        CheckAlone(entry.Value, found.End);
        if (kept is { } known)
        {
            return known.Stream;
        }

        var stream = PdfObjectStream.Open(_pdf, found, _budget);
        _budget.Objects.KeepStream(_pdf, entry.Value, Length, found, stream);
        return stream;
    }

    /// <summary>
    /// A parser at an offset; white space before an object is tolerated, nothing else.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The parser.</returns>
    private PdfParser At(int offset)
    {
        var position = offset;
        while (position < Length && PdfParser.IsWhite(_pdf[position]))
        {
            position++;
        }

        return new PdfParser(_pdf, position, Length, _budget);
    }

    /// <summary>
    /// A stream length written directly or as an integer object in the file (object streams; nothing is decoded to
    /// learn it, so no chain of streams can form).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private long DirectOrInFileLength(PdfValue? value)
    {
        if (value is not { IsReference: true })
        {
            return DirectLength(value);
        }

        if (Entry(value.ObjectNumber) is not { Type: 1 } entry)
        {
            throw PdfStructureException.Malformed("An object stream's /Length is not in the file.");
        }

        return DirectLength(ReadInFile(value.ObjectNumber, entry, build: true, references: null).Value);
    }

    /// <summary>
    /// A stream length written directly or as an integer object anywhere (in the file or in an object stream whose own
    /// length is written in the file).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private long IndirectLength(PdfValue? value)
    {
        if (value is not { IsReference: true })
        {
            return DirectLength(value);
        }

        if (Entry(value.ObjectNumber) is not { Type: 2 } entry)
        {
            return DirectOrInFileLength(value);
        }

        var found = ObjectStream(entry.Value).Read(entry.Extra, build: true);
        return found.Number == value.ObjectNumber ? DirectLength(found.Value) : throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
    }
}
