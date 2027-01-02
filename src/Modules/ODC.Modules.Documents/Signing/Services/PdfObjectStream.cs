namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The objects of an object stream (ISO 32000-2 §7.5.7): the decoded data with its header of number–offset pairs.
/// Each object is read from its own slot, which must hold exactly one value. An object stream has generation 0 (ISO
/// 32000-2 §7.5.8.3: an entry of type 2 names its number alone, "the generation number of the object stream shall be
/// implicitly 0"; review R6-Z01): pdf.js asks for generation 0, finds another one, rebuilds the cross-reference from the
/// text of the file and shows objects no check saw.
/// <para>
/// pdf.js reads the header and every slot of an object stream it opens, also those no entry names, and gives the whole
/// stream up when one of them cannot be read (review R6-A01). So <see cref="PdfFile"/> reads every slot of every object
/// stream an entry names, <see cref="PdfUpdate"/> every one of the update's, and only white space may stand between the
/// header's last pair and the first object, which pdf.js reads ahead with the header.
/// </para>
/// <para>
/// An <c>/Extends</c> entry decides nothing (review R6-D02: the Adobe PDF Library writes it, and the reader refused every
/// such file): pdf.js, PDFium, poppler, MuPDF and qpdf never follow it, since an object is found only through the entry
/// that names its stream and its index there. So the reader does not follow it either, and an object stream holds an
/// object only where an entry says; the reference itself counts like any other of the stream's dictionary (its
/// generation, and that no update adds the number it names as a new object).
/// </para>
/// </summary>
internal sealed class PdfObjectStream
{
    /// <summary>
    /// The decoded data.
    /// </summary>
    private readonly byte[] _data;

    /// <summary>
    /// Where the first object starts (<c>/First</c>).
    /// </summary>
    private readonly int _first;

    /// <summary>
    /// The object numbers and their offsets after <see cref="_first"/>, in ascending offsets.
    /// </summary>
    private readonly (int Number, int Offset)[] _pairs;

    /// <summary>
    /// The budget of the check.
    /// </summary>
    private readonly PdfBudget _budget;

    /// <summary>
    /// The objects built so far, by index: each slot is built once, however many readings of the check ask for it
    /// (review R3-V01).
    /// </summary>
    private readonly Dictionary<int, PdfObject> _built = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfObjectStream"/> class.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <param name="data">The decoded data.</param>
    /// <param name="first">The offset of the first object.</param>
    /// <param name="pairs">The numbers and offsets.</param>
    /// <param name="budget">The budget of the check.</param>
    private PdfObjectStream(int container, byte[] data, int first, (int Number, int Offset)[] pairs, PdfBudget budget)
    {
        Container = container;
        _data = data;
        _first = first;
        _pairs = pairs;
        _budget = budget;
    }

    /// <summary>
    /// Gets the object stream's number.
    /// </summary>
    public int Container { get; }

    /// <summary>
    /// Gets how many objects it holds.
    /// </summary>
    public int Count => _pairs.Length;

    /// <summary>
    /// Decodes an object stream and reads its header.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="container">The object stream, read with its data.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="plain">The stream's data decrypted, when the file is an encrypted one that was opened.</param>
    /// <returns>The object stream.</returns>
    public static PdfObjectStream Open(byte[] file, PdfObject container, PdfBudget budget, byte[]? plain = null)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(budget);
        if (container.Generation != 0)
        {
            throw PdfStructureException.Malformed("An object stream of a generation other than 0.");
        }

        if (!container.IsStream || container.Type != "ObjStm"
            || container.Value["N"] is not { } n || !n.TryInteger(out var count) || count < 0 || count > budget.Limits.MaxObjects
            || container.Value["First"] is not { } f || !f.TryInteger(out var first) || first < 0)
        {
            throw PdfStructureException.Malformed("An object stream without a valid /N and /First.");
        }

        var data = plain is null
            ? PdfStreams.Decode(file, container.DataStart, container.DataLength, container.Value, budget)
            : PdfStreams.Decode(plain, 0, plain.Length, container.Value, budget);
        if (first > data.Length)
        {
            throw PdfStructureException.Malformed("An object stream is shorter than its /First.");
        }

        // Each pair of the header takes at least four bytes ("0 0 "), so /N cannot claim more pairs than its header holds,
        // and the pairs kept count against the memory of the check (review R3-W04).
        if (count * 4 > first + 1)
        {
            throw PdfStructureException.Malformed("An object stream's /N is larger than its header.");
        }

        budget.OffsetsKept(count * 2);
        var parser = new PdfParser(data, 0, (int)first, budget);
        var pairs = new (int Number, int Offset)[(int)count];
        for (var i = 0; i < count; i++)
        {
            budget.Step();
            var number = parser.ReadInteger();
            var offset = parser.ReadInteger();
            if (number is < 0 or > int.MaxValue || offset < 0 || first + offset > data.Length || (i > 0 && offset <= pairs[i - 1].Offset))
            {
                throw PdfStructureException.Malformed("An object stream's header is out of order or out of range.");
            }

            pairs[i] = ((int)number, (int)offset);
        }

        var gap = data.AsSpan(parser.Position, (int)first + (pairs.Length > 0 ? pairs[0].Offset : 0) - parser.Position);
        budget.Bytes(gap.Length);
        foreach (var b in gap)
        {
            if (!PdfParser.IsWhite(b))
            {
                throw PdfStructureException.Malformed("An object stream holds something between its header and its first object.");
            }
        }

        return new PdfObjectStream(container.Number, data, (int)first, pairs, budget);
    }

    /// <summary>
    /// Gets the number of the object at an index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>The object number.</returns>
    public int NumberAt(int index) => index >= 0 && index < _pairs.Length
        ? _pairs[index].Number
        : throw PdfStructureException.Malformed("An index outside the object stream.");

    /// <summary>
    /// Reads the object at an index: exactly one value in its slot.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="build">Whether to build the value.</param>
    /// <param name="references">Called with the numbers and generations it refers to, or <see langword="null"/>.</param>
    /// <returns>The object.</returns>
    public PdfObject Read(int index, bool build, Action<int, int>? references = null)
    {
        var number = NumberAt(index);
        if (build && _built.TryGetValue(index, out var known))
        {
            return known;
        }

        var start = _first + _pairs[index].Offset;
        var end = index + 1 < _pairs.Length ? _first + _pairs[index + 1].Offset : _data.Length;
        var parser = new PdfParser(_data, start, end, _budget);
        var value = parser.ReadValue(build, references);
        if (!parser.AtEnd())
        {
            throw PdfStructureException.Malformed("An object stream's slot holds more than one value.");
        }

        var found = new PdfObject(number, 0, value) { Container = Container, Index = index };
        if (build)
        {
            _built[index] = found;
        }

        return found;
    }
}
