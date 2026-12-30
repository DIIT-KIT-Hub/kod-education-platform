using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// Writes a PDF 1.7 file object by object into a stream it never goes back in: of a report of a thousand pages only the
/// places of its objects stay in memory. The file has the form of <see cref="PdfObjectWriter"/>.
/// </summary>
public sealed class PdfFileWriter : IPdfObjects, IDisposable
{
    /// <summary>
    /// The place of an object that is reserved and not written yet.
    /// </summary>
    private const long Nowhere = -1;

    /// <summary>
    /// Where the file goes.
    /// </summary>
    private readonly Stream _output;

    /// <summary>
    /// Where the objects stand, by their numbers from one.
    /// </summary>
    private readonly List<long> _places = [];

    /// <summary>
    /// The digest of what was written, which names the file.
    /// </summary>
    private readonly IncrementalHash _digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>
    /// The compressed content of the stream being written.
    /// </summary>
    private readonly MemoryStream _packed = new();

    /// <summary>
    /// How much was written.
    /// </summary>
    private long _position;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfFileWriter"/> class and writes the head of the file.
    /// </summary>
    /// <param name="output">Where the file goes; it stays open.</param>
    public PdfFileWriter(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        Write("%PDF-1.7\n%"u8);
        Write([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);
    }

    /// <inheritdoc />
    public int Add(string value)
    {
        var number = Reserve();
        Set(number, value);
        return number;
    }

    /// <inheritdoc />
    public int Reserve()
    {
        _places.Add(Nowhere);
        return _places.Count;
    }

    /// <inheritdoc />
    public void Set(int number, string value)
    {
        Begin(number);
        Write(Encoding.Latin1.GetBytes(value));
        Write("\nendobj\n"u8);
    }

    /// <inheritdoc />
    public int AddStream(ReadOnlySpan<byte> content, string entries = "")
    {
        _packed.SetLength(0);
        using (var deflate = new ZLibStream(_packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        var number = Reserve();
        Begin(number);
        Write(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< /Length {_packed.Length} /Filter /FlateDecode {entries} >>\nstream\n")));
        Write(_packed.GetBuffer().AsSpan(0, (int)_packed.Length));
        Write("\nendstream\nendobj\n"u8);
        return number;
    }

    /// <summary>
    /// Writes the cross-reference table and the end of the file. Its identifier is the digest of everything before, so the
    /// same report gives the same bytes.
    /// </summary>
    /// <param name="root">The number of the catalog.</param>
    /// <param name="info">The number of the document information.</param>
    public void Finish(int root, int info)
    {
        var start = _position;
        var table = new StringBuilder();
        _ = table.Append(CultureInfo.InvariantCulture, $"xref\n0 {_places.Count + 1}\n0000000000 65535 f \n");
        foreach (var place in _places)
        {
            if (place == Nowhere)
            {
                throw new InvalidOperationException("A reserved object was never written.");
            }

            _ = table.Append(CultureInfo.InvariantCulture, $"{place:D10} 00000 n \n");
        }

        var id = Convert.ToHexStringLower(_digest.GetCurrentHash())[..32];
        _ = table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {_places.Count + 1} /Root {root} 0 R /Info {info} 0 R /ID [<{id}> <{id}>] >>\nstartxref\n{start}\n%%EOF\n");
        Write(Encoding.Latin1.GetBytes(table.ToString()));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _digest.Dispose();
        _packed.Dispose();
    }

    /// <summary>
    /// Remembers where an object stands and writes its number.
    /// </summary>
    /// <param name="number">The number.</param>
    private void Begin(int number)
    {
        if (_places[number - 1] != Nowhere)
        {
            throw new InvalidOperationException("An object is written once.");
        }

        _places[number - 1] = _position;
        Write(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n")));
    }

    /// <summary>
    /// Writes bytes.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    private void Write(ReadOnlySpan<byte> bytes)
    {
        _output.Write(bytes);
        _digest.AppendData(bytes);
        _position += bytes.Length;
    }
}
