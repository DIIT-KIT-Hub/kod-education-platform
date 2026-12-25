using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Writes the objects of a PDF 1.7 file with a classic cross-reference table: the plainest form, which every viewer and the
/// cabinet's own strict reader read the same way.
/// </summary>
internal sealed class PdfObjectWriter
{
    /// <summary>
    /// The objects by their numbers, from one; <see langword="null"/> for one that is reserved.
    /// </summary>
    private readonly List<byte[]?> _objects = [];

    /// <summary>
    /// Adds an object.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>Its number.</returns>
    public int Add(string value)
    {
        _objects.Add(Encoding.Latin1.GetBytes(value));
        return _objects.Count;
    }

    /// <summary>
    /// Takes a number for an object that is written later.
    /// </summary>
    /// <returns>The number.</returns>
    public int Reserve()
    {
        _objects.Add(null);
        return _objects.Count;
    }

    /// <summary>
    /// Writes a reserved object.
    /// </summary>
    /// <param name="number">The number taken for it.</param>
    /// <param name="value">The value.</param>
    public void Set(int number, string value) => _objects[number - 1] = Encoding.Latin1.GetBytes(value);

    /// <summary>
    /// Adds a compressed stream.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="entries">More entries of its dictionary.</param>
    /// <returns>The number of the object.</returns>
    public int AddStream(ReadOnlySpan<byte> content, string entries = "")
    {
        using var packed = new MemoryStream();
        using (var deflate = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        using var value = new MemoryStream();
        value.Write(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< /Length {packed.Length} /Filter /FlateDecode {entries} >>\nstream\n")));
        value.Write(packed.GetBuffer().AsSpan(0, (int)packed.Length));
        value.Write("\nendstream"u8);
        _objects.Add(value.ToArray());
        return _objects.Count;
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="root">The number of the catalog.</param>
    /// <param name="info">The number of the document information.</param>
    /// <param name="id">The identifier of the file in hexadecimal digits.</param>
    /// <returns>The bytes.</returns>
    public byte[] Write(int root, int info, string id)
    {
        using var file = new MemoryStream();
        file.Write("%PDF-1.7\n%"u8);
        file.Write([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);
        var table = new StringBuilder();
        for (var i = 0; i < _objects.Count; i++)
        {
            _ = table.Append(CultureInfo.InvariantCulture, $"{file.Position:D10} 00000 n \n");
            file.Write(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n")));
            file.Write(_objects[i] ?? throw new InvalidOperationException("A reserved object was never written."));
            file.Write("\nendobj\n"u8);
        }

        var start = file.Position;
        file.Write(Encoding.Latin1.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n{table}trailer\n<< /Size {_objects.Count + 1} /Root {root} 0 R /Info {info} 0 R /ID [<{id}> <{id}>] >>\nstartxref\n{start}\n%%EOF\n")));
        return file.ToArray();
    }
}
