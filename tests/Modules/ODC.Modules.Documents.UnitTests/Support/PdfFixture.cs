using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Writes small PDFs as text the way real writers lay them out: objects, a cross-reference table listing each where it
/// stands, the trailer and <c>startxref</c>; incremental updates with <c>/Prev</c>; a signature dictionary whose byte
/// range is filled in once the file is whole.
/// </summary>
internal static partial class PdfFixture
{
    /// <summary>
    /// The byte range of a signature dictionary before <see cref="Sign"/> fills it in (fixed width, so no offset moves).
    /// </summary>
    public const string ByteRange = "/ByteRange [0 0000000000 0000000000 0000000000]";

    /// <summary>
    /// A complete file.
    /// </summary>
    /// <param name="trailer">The entries of the trailer besides <c>/Size</c>.</param>
    /// <param name="objects">The objects, by number.</param>
    /// <returns>The file as text.</returns>
    public static string Write(string trailer, params (int Number, string Body)[] objects)
        => Append("%PDF-1.7\n%âãÏÓ\n", trailer, objects, previous: false);

    /// <summary>
    /// Appends an incremental update: its objects, a table listing each of them, the trailer with <c>/Prev</c>.
    /// </summary>
    /// <param name="pdf">The file so far.</param>
    /// <param name="trailer">The entries of the trailer besides <c>/Size</c> and <c>/Prev</c>.</param>
    /// <param name="objects">The objects, by number.</param>
    /// <param name="entries">Extra subsections of the table.</param>
    /// <returns>The file as text.</returns>
    public static string Append(string pdf, string trailer, (int Number, string Body)[] objects, string entries = "")
        => Append(pdf, trailer, objects, previous: true, entries);

    /// <summary>
    /// Writes a stream object's body: its dictionary with the length and its data.
    /// </summary>
    /// <param name="dictionary">The entries of the dictionary besides <c>/Length</c>.</param>
    /// <param name="data">The data.</param>
    /// <returns>The body.</returns>
    public static string Stream(string dictionary, byte[] data)
        => string.Create(CultureInfo.InvariantCulture, $"<< {dictionary} /Length {data.Length} >> stream\n{Encoding.Latin1.GetString(data)}\nendstream");

    /// <summary>
    /// Gets the offset the last <c>startxref</c> of a file names.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The offset.</returns>
    public static long StartXref(string pdf)
    {
        var at = pdf.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length;
        return long.Parse(pdf.AsSpan(at).Trim().ToString().Split('\n')[0], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Gets the <c>/Size</c> of the newest section of a file (its trailer, or its cross-reference stream's dictionary);
    /// for a file whose <c>startxref</c> points nowhere (a broken file a test builds on purpose), its last <c>/Size</c>.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The size.</returns>
    public static int SizeOf(string pdf)
    {
        var section = StartXref(pdf);
        var found = section >= 0 && section < pdf.Length ? pdf.IndexOf("/Size ", (int)section, StringComparison.Ordinal) : -1;
        var at = (found >= 0 ? found : pdf.LastIndexOf("/Size ", StringComparison.Ordinal)) + "/Size ".Length;
        var digits = pdf.AsSpan(at);
        return int.Parse(digits[..digits.IndexOfAnyExceptInRange('0', '9')], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Gets where an object is defined (the last definition of the number).
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="number">The object number.</param>
    /// <returns>The offset.</returns>
    public static int OffsetOf(string pdf, int number)
        => pdf.LastIndexOf(string.Create(CultureInfo.InvariantCulture, $"\n{number} 0 obj"), StringComparison.Ordinal) + 1;

    /// <summary>
    /// Fills in the byte range of the last signature dictionary: everything but its <c>/Contents</c> string.
    /// </summary>
    /// <param name="pdf">The file with <see cref="ByteRange"/> and the contents written.</param>
    /// <returns>The file and its byte range (an empty range when the file has no signature to fill in).</returns>
    public static (byte[] Pdf, PdfByteRange Range) Sign(string pdf)
    {
        var range = pdf.LastIndexOf(ByteRange, StringComparison.Ordinal);
        if (range < 0)
        {
            return (Encoding.Latin1.GetBytes(pdf), default);
        }

        var contents = pdf.IndexOf("/Contents", range, StringComparison.Ordinal);
        var first = pdf.IndexOf('<', contents);
        var second = pdf.IndexOf('>', first) + 1;
        var filled = string.Create(CultureInfo.InvariantCulture, $"/ByteRange [0 {first:D10} {second:D10} {pdf.Length - second:D10}]");
        var text = string.Concat(pdf.AsSpan(0, range), filled, pdf.AsSpan(range + ByteRange.Length));
        return (Encoding.Latin1.GetBytes(text), new PdfByteRange(first, second, pdf.Length - second));
    }

    /// <summary>
    /// Compresses bytes with zlib (Flate).
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The compressed bytes.</returns>
    public static byte[] Flate(byte[] bytes)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Writes objects and their table.
    /// </summary>
    /// <param name="pdf">The file so far.</param>
    /// <param name="trailer">The entries of the trailer.</param>
    /// <param name="objects">The objects.</param>
    /// <param name="previous">Whether the table follows another one (<c>/Prev</c>).</param>
    /// <param name="entries">Extra subsections of the table.</param>
    /// <returns>The file as text.</returns>
    private static string Append(string pdf, string trailer, (int Number, string Body)[] objects, bool previous, string entries = "")
    {
        var text = new StringBuilder(pdf);
        var offsets = new SortedDictionary<int, int>();
        foreach (var (number, body) in objects)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        // One more than the highest number of the whole file, never below the size the file had (review R3-X04).
        var size = Numbers().Matches(text.ToString()).Select(static m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max() + 1;
        if (previous)
        {
            size = Math.Max(size, SizeOf(pdf));
        }

        var at = text.Length;
        text.Append("xref\n");
        if (!previous)
        {
            text.Append("0 1\n0000000000 65535 f \n");
        }

        foreach (var (number, offset) in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
        }

        text.Append(entries).Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} ");
        if (previous)
        {
            text.Append(CultureInfo.InvariantCulture, $"/Prev {StartXref(pdf)} ");
        }

        return text.Append(CultureInfo.InvariantCulture, $"{trailer} >>\nstartxref\n{at}\n%%EOF\n").ToString();
    }

    /// <summary>
    /// Finds the headers of indirect objects.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"(?m)^(\d+) 0 obj")]
    private static partial Regex Numbers();
}
