using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Signed PDFs whose last revision is written in each of the ways a PDF may be.
/// </summary>
internal static class SignedPdfs
{
    /// <summary>
    /// How long the hexadecimal value of a signature is.
    /// </summary>
    private const int ContentsLength = 16384;

    /// <summary>
    /// How a revision lists its objects.
    /// </summary>
    internal enum Section
    {
        /// <summary>A classic table.</summary>
        Table = 0,

        /// <summary>A cross-reference stream.</summary>
        Stream = 1,

        /// <summary>A table with a stream beside it (a hybrid file).</summary>
        Hybrid = 2,
    }

    /// <summary>
    /// Signs a PDF of one page with a time-stamped CAdES signature.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="service">The time-stamping service.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <param name="section">How the signer's revision lists its objects.</param>
    /// <param name="isIndirect">Whether the lists of annotations and fields and the form are objects of their own.</param>
    /// <param name="hasStore">Whether validation data follow the signature.</param>
    /// <returns>The file.</returns>
    public static byte[] Sign(X509Certificate2 signer, X509Certificate2 service, DateTimeOffset at, Section section = Section.Table, bool isIndirect = false, bool hasStore = false)
    {
        var basis = PdfFixture.Write(
            "/Root 1 0 R",
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"));
        var form = isIndirect ? "6 0 R" : "<< /Fields [8 0 R] /SigFlags 3 >>";
        var annotations = isIndirect ? "7 0 R" : "[8 0 R]";
        List<(int Number, string Body)> objects =
        [
            (1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm {form} >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> /Annots {annotations} >>"),
        ];
        if (isIndirect)
        {
            objects.Add((5, "[8 0 R]"));
            objects.Add((6, "<< /Fields 5 0 R /SigFlags 3 >>"));
            objects.Add((7, "[8 0 R]"));
        }

        objects.Add((8, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [0 0 0 0] /F 132 /V 9 0 R /P 3 0 R >>"));
        objects.Add((9, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', ContentsLength)}> >>"));
        var (pdf, range) = PdfFixture.Sign(Append(basis, section, [.. objects]));
        byte[] covered = [.. pdf.AsSpan(0, range.FirstLength), .. pdf.AsSpan(range.SecondOffset)];
        var signature = SignedElsewhere.Stamp(SignedElsewhere.Cades(covered, detached: true, signer), service, at);
        Encoding.ASCII.GetBytes(Convert.ToHexString(signature)).CopyTo(pdf, range.FirstLength + 1);
        return hasStore
            ? Encoding.Latin1.GetBytes(Append(
                Encoding.Latin1.GetString(pdf),
                section == Section.Hybrid ? Section.Table : section,
                [
                    (1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm {form} /DSS 11 0 R >>"),
                    (11, "<< /Type /DSS /Certs [12 0 R] >>"),
                    (12, PdfFixture.Stream(string.Empty, signer.RawData)),
                ]))
            : pdf;
    }

    /// <summary>
    /// Whether the last section of a PDF is a classic table.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>Whether it is.</returns>
    public static bool EndsWithTable(byte[] pdf)
        => pdf.AsSpan((int)PdfFixture.StartXref(Encoding.Latin1.GetString(pdf))).StartsWith("xref"u8);

    /// <summary>
    /// Appends a revision.
    /// </summary>
    /// <param name="pdf">The file so far.</param>
    /// <param name="section">How it lists its objects.</param>
    /// <param name="objects">The objects.</param>
    /// <returns>The file as text.</returns>
    private static string Append(string pdf, Section section, (int Number, string Body)[] objects)
    {
        if (section == Section.Table)
        {
            return PdfFixture.Append(pdf, "/Root 1 0 R", objects);
        }

        var text = new StringBuilder(pdf);
        var rows = new SortedDictionary<int, int>();
        foreach (var (number, body) in objects)
        {
            rows[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var last = objects.Max(static o => o.Number);
        var container = last + 1;
        var size = Math.Max(PdfFixture.SizeOf(pdf), last + 3);
        if (section == Section.Hybrid)
        {
            // An object only the stream lists, as Word does with those its table cannot hold.
            var extra = last + 2;
            var hidden = new SortedDictionary<int, int> { [extra] = text.Length };
            text.Append(CultureInfo.InvariantCulture, $"{extra} 0 obj\n<< /Note (hybrid) >>\nendobj\n");
            var stream = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{container} 0 obj\n{Listing(hidden, size, string.Empty)}\nendobj\n");
            var table = text.Length;
            text.Append("xref\n");
            foreach (var (number, offset) in rows)
            {
                text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
            }

            return text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Prev {PdfFixture.StartXref(pdf)} /XRefStm {stream} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n").ToString();
        }

        var at = text.Length;
        rows[container] = at;
        var listing = Listing(rows, size, string.Create(CultureInfo.InvariantCulture, $" /Prev {PdfFixture.StartXref(pdf)} /Root 1 0 R"));
        return text.Append(CultureInfo.InvariantCulture, $"{container} 0 obj\n{listing}\nendobj\nstartxref\n{at}\n%%EOF\n").ToString();
    }

    /// <summary>
    /// Writes a cross-reference stream.
    /// </summary>
    /// <param name="rows">The numbers with their offsets.</param>
    /// <param name="size">The size of the trailer.</param>
    /// <param name="trailer">What else its dictionary holds.</param>
    /// <returns>The body of the object.</returns>
    private static string Listing(SortedDictionary<int, int> rows, int size, string trailer)
    {
        var index = string.Join(' ', rows.Keys.Select(static n => string.Create(CultureInfo.InvariantCulture, $"{n} 1")));
        byte[] data = [.. rows.Values.SelectMany(static o => new byte[] { 1, (byte)(o >> 24), (byte)(o >> 16), (byte)(o >> 8), (byte)o, 0, 0 })];
        return PdfFixture.Stream(string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {size} /W [1 4 2] /Index [{index}]{trailer}"), data);
    }
}
