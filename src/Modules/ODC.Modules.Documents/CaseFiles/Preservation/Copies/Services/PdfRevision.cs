using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// An incremental update (ISO 32000-2 §7.5.6) being written after the last byte of a PDF, by the rules the server's own check has
/// for updates (<see cref="PdfUpdate"/>, <see cref="PdfIncrement"/>): plain objects under numbers nothing ever used or referred to,
/// a changed object under its own number and generation, a <c>/Size</c> above every number, and a cross-reference of the kind the
/// file ends with (a hybrid file gets a plain table, which every reader of its table understands).
/// </summary>
internal sealed class PdfRevision : IDisposable
{
    /// <summary>
    /// The width the byte range is written in, before its numbers are known.
    /// </summary>
    private const int RangeWidth = 40;

    /// <summary>
    /// The highest object number a reader is sure to take (ISO 32000-1 Annex C).
    /// </summary>
    private const int HighestNumber = 8_388_607;

    /// <summary>
    /// The version the update follows.
    /// </summary>
    private readonly byte[] _previous;

    /// <summary>
    /// That version as it was read.
    /// </summary>
    private readonly PdfFile _file;

    /// <summary>
    /// The new version.
    /// </summary>
    private readonly MemoryStream _output;

    /// <summary>
    /// Where the objects of the update stand.
    /// </summary>
    private readonly SortedDictionary<int, (int Offset, int Generation)> _entries = [];

    /// <summary>
    /// The next number to try.
    /// </summary>
    private int _next;

    /// <summary>
    /// Where the byte range of the time-stamp is written, or -1.
    /// </summary>
    private int _rangeAt = -1;

    /// <summary>
    /// Where the contents of the time-stamp begin and end.
    /// </summary>
    private (int Start, int End) _contents;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfRevision"/> class.
    /// </summary>
    /// <param name="previous">The version the update follows.</param>
    /// <param name="file">That version as it was read.</param>
    public PdfRevision(byte[] previous, PdfFile file)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(file);
        _previous = previous;
        _file = file;
        if (file.Trailer["Size"] is not { } given || !given.TryInteger(out var size) || size <= file.HighestInUse || size > HighestNumber)
        {
            throw PdfStructureException.Malformed("The trailer's /Size does not cover the objects of the file.");
        }

        _next = (int)size;
        _output = new MemoryStream(previous.Length + 0x10000);
        _output.Write(previous);
        _output.WriteByte((byte)'\n');
    }

    /// <summary>
    /// Takes an unused number.
    /// </summary>
    /// <returns>The number.</returns>
    public int NewNumber()
    {
        while (_file.EverUsed(_next) || _file.IsReferenced(_next) || _file.IsContainer(_next))
        {
            _next++;
        }

        return _next < HighestNumber ? _next++ : throw PdfStructureException.Limit("The file has no free object numbers.");
    }

    /// <summary>
    /// Adds an object.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>A reference to it.</returns>
    public PdfValue Add(PdfValue value)
    {
        var number = NewNumber();
        Define(number, 0, value);
        return PdfValue.ReferenceTo(number, 0);
    }

    /// <summary>
    /// Adds an object under a number taken before.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="value">Its value.</param>
    public void AddAt(int number, PdfValue value) => Define(number, 0, value);

    /// <summary>
    /// Adds a compressed stream.
    /// </summary>
    /// <param name="data">Its content.</param>
    /// <returns>A reference to it.</returns>
    public PdfValue AddStream(byte[] data)
    {
        var number = NewNumber();
        Begin(number, 0);
        WriteStream("<< /Filter /FlateDecode", data);
        return PdfValue.ReferenceTo(number, 0);
    }

    /// <summary>
    /// Writes an object of the file again.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <param name="value">Its new value.</param>
    public void Redefine(int number, PdfValue value)
        => Define(number, _file.LastDefinition(number)?.Generation ?? throw PdfStructureException.Malformed("An object to write again is not there."), value);

    /// <summary>
    /// Adds the dictionary of a document time-stamp with room for its token (ETSI EN 319 142-1 §5.4.3).
    /// </summary>
    /// <param name="tokenSize">The room, in bytes.</param>
    /// <returns>A reference to it.</returns>
    public PdfValue AddTimeStamp(int tokenSize)
    {
        var number = NewNumber();
        Begin(number, 0);
        Write("<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 /V 0 /ByteRange ");
        _rangeAt = (int)_output.Position;
        Write(new string(' ', RangeWidth));
        Write(" /Contents ");
        var start = (int)_output.Position;
        Write("<" + new string('0', tokenSize * 2) + ">");
        _contents = (start, (int)_output.Position);
        Write(" >>\nendobj\n");
        return PdfValue.ReferenceTo(number, 0);
    }

    /// <summary>
    /// Writes the cross-reference and ends the file. The byte range of a time-stamp then covers the whole file but its contents.
    /// </summary>
    /// <returns>The new version, and the contents the token goes into.</returns>
    public (byte[] Content, PdfByteRange Range) Finish()
    {
        var isStream = !IsTable();
        var stream = isStream ? NewNumber() : -1;
        AvoidContainers();
        var at = (int)_output.Position;
        var trailer = Trailer();
        if (isStream)
        {
            _entries[stream] = (at, 0);
            Write(string.Create(CultureInfo.InvariantCulture, $"{stream} 0 obj\n"));
            WriteStream($"<< /Type /XRef {trailer} /W [1 4 2] /Index [{Index()}] /Filter /FlateDecode", Entries());
        }
        else
        {
            WriteTable();
            Write($"trailer\n<< {trailer} >>\n");
        }

        Write(string.Create(CultureInfo.InvariantCulture, $"startxref\n{at}\n%%EOF\n"));
        var content = _output.ToArray();
        if (_rangeAt < 0)
        {
            return (content, default);
        }

        var range = new PdfByteRange(_contents.Start, _contents.End, content.Length - _contents.End);
        var text = string.Create(CultureInfo.InvariantCulture, $"[0 {range.FirstLength} {range.SecondOffset} {range.SecondLength}]").PadRight(RangeWidth);
        Encoding.ASCII.GetBytes(text).CopyTo(content, _rangeAt);
        return (content, range);
    }

    /// <inheritdoc />
    public void Dispose() => _output.Dispose();

    /// <summary>
    /// Writes an object.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <param name="generation">Its generation.</param>
    /// <param name="value">Its value.</param>
    private void Define(int number, int generation, PdfValue value)
    {
        Begin(number, generation);
        Write(PdfSerializer.Write(value));
        Write("\nendobj\n");
    }

    /// <summary>
    /// Writes the header of an object and remembers where it stands.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <param name="generation">Its generation.</param>
    private void Begin(int number, int generation)
    {
        AvoidContainers();
        _entries.Add(number, ((int)_output.Position, generation));
        Write(string.Create(CultureInfo.InvariantCulture, $"{number} {generation} obj\n"));
    }

    /// <summary>
    /// Moves on when the next offset is the number of an object stream: a reader may take the one for the other.
    /// </summary>
    private void AvoidContainers()
    {
        while (_file.IsContainer((int)_output.Position))
        {
            _output.WriteByte((byte)'\n');
        }
    }

    /// <summary>
    /// Writes a compressed stream after the entries of its dictionary, and ends the object.
    /// </summary>
    /// <param name="dictionary">The beginning of the dictionary.</param>
    /// <param name="data">The content.</param>
    private void WriteStream(string dictionary, byte[] data)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        Write(string.Create(CultureInfo.InvariantCulture, $"{dictionary} /Length {packed.Length} >>\nstream\n"));
        packed.Position = 0;
        packed.CopyTo(_output);
        Write("\nendstream\nendobj\n");
    }

    /// <summary>
    /// Writes text of single bytes.
    /// </summary>
    /// <param name="text">The text.</param>
    private void Write(string text) => _output.Write(Encoding.ASCII.GetBytes(text));

    /// <summary>
    /// Whether the file ends with a cross-reference table (a hybrid file too) rather than a stream.
    /// </summary>
    /// <returns>Whether it does.</returns>
    private bool IsTable()
    {
        var at = (int)_file.StartXref;
        while (at < _previous.Length && PdfParser.IsWhite(_previous[at]))
        {
            at++;
        }

        return _previous.AsSpan(at).StartsWith("xref"u8);
    }

    /// <summary>
    /// The entries of the trailer: those a reader needs, the others stand in the trailers before.
    /// </summary>
    /// <returns>Their text.</returns>
    private string Trailer()
    {
        var was = _file.Trailer;
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"/Size {_next} /Root {PdfSerializer.Write(was["Root"]!)}");
        if (was["Info"] is { IsReference: true } info)
        {
            text.Append(" /Info ").Append(PdfSerializer.Write(info));
        }

        if (was["ID"] is { IsArray: true, Items: [{ Kind: PdfValueKind.String } first, { Kind: PdfValueKind.String }] })
        {
            // The first identifier stays that of the document, the second one is of this version (ISO 32000-2 §14.4).
            var version = Convert.ToHexString(SHA256.HashData(_previous).AsSpan(0, 16));
            text.Append(" /ID [").Append(PdfSerializer.Write(first)).Append(" <").Append(version).Append(">]");
        }

        text.Append(CultureInfo.InvariantCulture, $" /Prev {_file.StartXref}");
        return text.ToString();
    }

    /// <summary>
    /// The runs of consecutive numbers of the update.
    /// </summary>
    /// <returns>The first number and the count of each.</returns>
    private List<(int First, int Count)> Runs()
    {
        var runs = new List<(int First, int Count)>();
        foreach (var number in _entries.Keys)
        {
            if (runs.Count > 0 && runs[^1].First + runs[^1].Count == number)
            {
                runs[^1] = (runs[^1].First, runs[^1].Count + 1);
            }
            else
            {
                runs.Add((number, 1));
            }
        }

        return runs;
    }

    /// <summary>
    /// The <c>/Index</c> of a cross-reference stream.
    /// </summary>
    /// <returns>Its text.</returns>
    private string Index() => string.Join(' ', Runs().Select(static r => string.Create(CultureInfo.InvariantCulture, $"{r.First} {r.Count}")));

    /// <summary>
    /// The rows of a cross-reference stream: the kind, four bytes of the offset, two of the generation.
    /// </summary>
    /// <returns>The rows.</returns>
    private byte[] Entries()
    {
        var rows = new List<byte>(_entries.Count * 7);
        foreach (var (offset, generation) in _entries.Values)
        {
            rows.AddRange([1, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, (byte)(generation >> 8), (byte)generation]);
        }

        return [.. rows];
    }

    /// <summary>
    /// Writes a cross-reference table, a row of exactly twenty bytes per object.
    /// </summary>
    private void WriteTable()
    {
        Write("xref\n");
        foreach (var (first, count) in Runs())
        {
            Write(string.Create(CultureInfo.InvariantCulture, $"{first} {count}\n"));
            for (var number = first; number < first + count; number++)
            {
                var (offset, generation) = _entries[number];
                Write(string.Create(CultureInfo.InvariantCulture, $"{offset:D10} {generation:D5} n \n"));
            }
        }
    }
}
