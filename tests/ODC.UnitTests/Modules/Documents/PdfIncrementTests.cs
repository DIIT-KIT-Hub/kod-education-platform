using System.Globalization;
using System.IO.Compression;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// What the incremental update of a PAdES signature may change (review H2): a signature with its field, widget and
/// appearance is accepted, while every way of changing what the signed version shows — a redefined content stream or
/// font, another page content, a page added, an annotation drawn over the page, a form value, an action on opening, a
/// cross-reference pointing at an older definition or freeing an object — is refused.
/// </summary>
public sealed class PdfIncrementTests
{
    /// <summary>The signed version: one page that says "Pay 100", a text field, the document information.</summary>
    private static readonly string Basis =
        "%PDF-1.7\n"
        + "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"
        + "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n"
        + "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >> endobj\n"
        + "4 0 obj << /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream endobj\n"
        + "5 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj\n"
        + "6 0 obj << /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >> endobj\n"
        + "7 0 obj << /Producer (Word) /ModDate (D:20261201) >> endobj\n"
        + "trailer << /Size 8 /Root 1 0 R /Info 7 0 R >>\n%%EOF\n";

    /// <summary>The objects a signer adds: the field with its widget, the signature and its appearance.</summary>
    private static readonly (int Number, string Body)[] Signature =
    [
        (8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [400 10 590 60] /V 9 0 R /P 3 0 R /AP << /N 10 0 R >> >>"),
        (9, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached /ByteRange [0 0 0 0] /Contents <00> /M (D:20261206) >>"),
        (10, "<< /Type /XObject /Subtype /Form /BBox [0 0 190 50] /Length 3 >> stream\nq Q\nendstream"),
    ];

    /// <summary>The validation data of a B-LT signature: the catalog with its store, the store and its data.</summary>
    private static readonly (int Number, string Body)[] LongTerm =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>"),
        (11, "<< /Type /DSS /Certs [12 0 R] /OCSPs [13 0 R] >>"),
        (12, "<< /Length 4 >> stream\nCERT\nendstream"),
        (13, "<< /Length 4 >> stream\nOCSP\nendstream"),
        (14, "<< /Producer (IIT) /CreationDate (D:20261207) >>"),
    ];

    [Fact]
    public void A_signature_with_its_field_widget_and_appearance_is_accepted()
    {
        (int, string)[] update =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 8 0 R] >>"),
            (7, "<< /Producer (IIT) /ModDate (D:20261206) >>"),
            .. Signature,
        ];

        Assert.True(Check(Update(update)));

        // The same update with a cross-reference listing every object, the unchanged ones at their current place.
        Assert.True(Check(Update(update, fullTable: true)));

        // White space laid out differently changes nothing.
        Assert.True(Check(Update([(3, "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>/Annots[6 0 R 8 0 R]>>"), .. Signature])));

        // Some signers write the catalog again with an exact copy of the root of the page tree.
        Assert.True(Check(Update([(1, "<< /Type /Catalog /Pages 11 0 R >>"), (11, "<< /Type /Pages /Count 1 /Kids [ 3 0 R ] >>"), .. Signature])));
        Assert.False(Check(Update([(1, "<< /Type /Catalog /Pages 11 0 R >>"), (11, "<< /Type /Pages /Count 2 /Kids [3 0 R 3 0 R] >>"), .. Signature])));
    }

    [Theory]
    [InlineData("a content stream redefined", 4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")]
    [InlineData("a font redefined", 5, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")]
    [InlineData("another page content", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 11 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("other page resources", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 11 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("an annotation drawn over the page", 11, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("an annotation listed on the page", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 11 0 R] >>")]
    [InlineData("an annotation taken off the page", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [] >>")]
    [InlineData("a form value changed", 6, "<< /FT /Tx /T (Amount) /V (900) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>")]
    [InlineData("a page added", 2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>")]
    [InlineData("a page of its own", 11, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>")]
    [InlineData("a text field of its own", 11, "<< /FT /Tx /T (Total) /V (900) /Type /Annot /Subtype /Widget /Rect [10 40 90 60] >>")]
    [InlineData("an action on opening", 1, "<< /Type /Catalog /Pages 2 0 R /OpenAction << /S /JavaScript /JS (app.alert(1)) >> >>")]
    [InlineData("optional content switched", 1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [11 0 R] /D << /OFF [11 0 R] >> >> >>")]
    [InlineData("a new catalog with other pages", 12, "<< /Type /Catalog /Pages 11 0 R >>")]
    [InlineData("the information turned into a font", 7, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")]
    public void An_update_that_changes_what_the_document_shows_is_refused(string change, int number, string body)
    {
        // The object the change refers to as 11; each is harmless on its own, so only the change itself is refused.
        (int, string)[] extra = change switch
        {
            "another page content" => [(11, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")],
            "other page resources" => [(11, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")],
            "optional content switched" => [(11, "<< /Type /OCG /Name (Amount) >>")],
            _ => [],
        };
        Assert.True(Check(Update([.. extra, .. Signature])), change);

        Assert.False(Check(Update([(number, body), .. extra, .. Signature])), change);
    }

    [Fact]
    public void A_cross_reference_must_list_the_update_or_the_current_definitions()
    {
        // A signed version that was itself updated: the second definition of the content stream is the current one.
        var older = Basis.IndexOf("4 0 obj", StringComparison.Ordinal);
        var basis = Basis + "4 0 obj << /Length 29 >> stream\nBT /F1 12 Tf (Pay 200) Tj ET\nendstream endobj\ntrailer << /Size 8 /Root 1 0 R >>\n%%EOF\n";
        var current = basis.LastIndexOf("4 0 obj", StringComparison.Ordinal);

        Assert.True(Check(Update(Signature, basis: basis, table: $"4 1\n{current:D10} 00000 n \n")));
        Assert.False(Check(Update(Signature, basis: basis, table: $"4 1\n{older:D10} 00000 n \n")), "an older definition");
        Assert.False(Check(Update(Signature, table: $"4 1\n{Basis.IndexOf("5 0 obj", StringComparison.Ordinal):D10} 00000 n \n")), "another object");
        Assert.False(Check(Update(Signature, table: "4 1\n0000000000 65535 f \n")), "a content stream freed");
        Assert.False(Check(Update(Signature, noTable: true)), "no cross-reference at all");
    }

    [Fact]
    public void An_update_written_with_compressed_objects_is_checked_too()
    {
        var page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 8 0 R] >>";
        Assert.True(Check(Compressed(page)));
        Assert.False(Check(Compressed(page.Replace("/Contents 4 0 R", "/Contents 9 0 R", StringComparison.Ordinal))));
    }

    [Fact]
    public void The_validation_data_of_a_long_term_signature_may_follow_the_signed_bytes()
    {
        Assert.True(Validation(LongTerm), "the document security store");
        Assert.True(PdfIncrement.IsHarmless(Validated(LongTerm).Pdf, Basis.Length), "the whole update since the signed version");
    }

    [Theory]
    [InlineData("the catalog with an action on opening", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R /OpenAction 15 0 R >>")]
    [InlineData("the catalog with other pages", 1, "<< /Type /Catalog /Pages 15 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>")]
    [InlineData("a content stream redefined", 4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")]
    [InlineData("a page redefined", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("a page of its own", 15, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>")]
    [InlineData("an annotation of its own", 15, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("another signature", 15, "<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 0 0 0] /Contents <00> >>")]
    public void Validation_data_that_changes_anything_else_is_refused(string change, int number, string body)
    {
        Assert.False(Validation([.. LongTerm.Where(o => o.Number != number), (number, body)]), change);
    }

    [Fact]
    public void Validation_data_must_keep_the_catalog_as_the_root()
    {
        var file = Validated(LongTerm);
        var text = Encoding.Latin1.GetString(file.Pdf);
        var at = text.LastIndexOf("/Root 1 0 R", StringComparison.Ordinal);
        var other = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), "/Root 11 0 R", text.AsSpan(at + "/Root 1 0 R".Length)));

        Assert.False(PdfIncrement.IsValidationData(other, file.BasisLength));
        Assert.False(PdfIncrement.IsValidationData(Signed().Pdf, Signed().Pdf.Length), "nothing after the signed bytes");
    }

    /// <summary>
    /// Checks the validation data appended to the signed version.
    /// </summary>
    /// <param name="objects">The objects of the validation data.</param>
    /// <returns>Whether they are only validation data.</returns>
    private static bool Validation((int Number, string Body)[] objects)
    {
        var file = Validated(objects);
        return PdfIncrement.IsValidationData(file.Pdf, file.BasisLength);
    }

    /// <summary>
    /// Appends validation data to the signed version.
    /// </summary>
    /// <param name="objects">The objects of the validation data.</param>
    /// <returns>The file and the length of its signed bytes.</returns>
    private static (byte[] Pdf, int BasisLength) Validated((int Number, string Body)[] objects) =>
        Update(objects, basis: Encoding.Latin1.GetString(Signed().Pdf));

    /// <summary>
    /// The basis with a signature and its field.
    /// </summary>
    /// <returns>The signed version and the length of the basis.</returns>
    private static (byte[] Pdf, int BasisLength) Signed() =>
        Update([(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> >>"), .. Signature]);

    /// <summary>
    /// Checks a whole file whose signed version is <paramref name="file"/>'s basis.
    /// </summary>
    /// <param name="file">The file and the length of its signed version.</param>
    /// <returns>Whether the update is harmless.</returns>
    private static bool Check((byte[] Pdf, int BasisLength) file) => PdfIncrement.IsHarmless(file.Pdf, file.BasisLength);

    /// <summary>
    /// Appends an incremental update with a cross-reference table.
    /// </summary>
    /// <param name="objects">The objects of the update.</param>
    /// <param name="basis">The signed version.</param>
    /// <param name="table">Extra subsections of the table.</param>
    /// <param name="fullTable">Whether the table lists the unchanged objects of the signed version too.</param>
    /// <param name="noTable">Whether to leave the table out.</param>
    /// <returns>The file and the length of its signed version.</returns>
    private static (byte[] Pdf, int BasisLength) Update((int Number, string Body)[] objects, string? basis = null, string table = "", bool fullTable = false, bool noTable = false)
    {
        basis ??= Basis;
        var text = new StringBuilder(basis);
        var offsets = new Dictionary<int, int>();
        foreach (var (number, body) in objects)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj {body} endobj\n");
        }

        if (fullTable)
        {
            for (var number = 1; number <= 7; number++)
            {
                offsets.TryAdd(number, basis.LastIndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1);
            }
        }

        if (!noTable)
        {
            var at = text.Length;
            text.Append("xref\n0 1\n0000000000 65535 f \n");
            foreach (var (number, offset) in offsets.OrderBy(static o => o.Key))
            {
                text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
            }

            text.Append(table).Append(CultureInfo.InvariantCulture, $"trailer << /Size 11 /Root 1 0 R >>\nstartxref\n{at}\n");
        }

        text.Append("%%EOF\n");
        return (Encoding.Latin1.GetBytes(text.ToString()), basis.Length);
    }

    /// <summary>
    /// Appends an update whose page sits in a compressed object stream listed by a cross-reference stream with a PNG
    /// predictor, as newer writers produce it.
    /// </summary>
    /// <param name="page">The page's new definition.</param>
    /// <returns>The file and the length of its signed version.</returns>
    private static (byte[] Pdf, int BasisLength) Compressed(string page)
    {
        var text = new StringBuilder(Basis);
        var offsets = new Dictionary<int, int>();
        foreach (var (number, body) in Signature)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj {body} endobj\n");
        }

        var objects = "3 0 " + page;
        var packed = Flate(Encoding.Latin1.GetBytes(objects));
        offsets[20] = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"20 0 obj << /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length {packed.Length} >> stream\n")
            .Append(Encoding.Latin1.GetString(packed)).Append("\nendstream endobj\n");

        // Rows of W [1 4 2]: object 3 in stream 20, then 8, 9, 10, 20 and the cross-reference stream 21 itself.
        offsets[21] = text.Length;
        var rows = new List<byte[]> { Row(2, 20, 0) };
        foreach (var number in (int[])[8, 9, 10, 20, 21])
        {
            rows.Add(Row(1, offsets[number], 0));
        }

        var predicted = new List<byte>();
        for (var r = 0; r < rows.Count; r++)
        {
            predicted.Add(2);
            predicted.AddRange(rows[r].Select((b, c) => (byte)(b - (r > 0 ? rows[r - 1][c] : 0))));
        }

        var data = Flate([.. predicted]);
        text.Append(CultureInfo.InvariantCulture, $"21 0 obj << /Type /XRef /Size 22 /Root 1 0 R /W [1 4 2] /Index [3 1 8 3 20 2] /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 7 >> /Length {data.Length} >> stream\n")
            .Append(Encoding.Latin1.GetString(data)).Append(CultureInfo.InvariantCulture, $"\nendstream endobj\nstartxref\n{offsets[21]}\n%%EOF\n");
        return (Encoding.Latin1.GetBytes(text.ToString()), Basis.Length);

        static byte[] Row(byte kind, int second, int third) =>
            [kind, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third];
    }

    /// <summary>
    /// Compresses bytes with zlib (Flate).
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The compressed bytes.</returns>
    private static byte[] Flate(byte[] bytes)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return buffer.ToArray();
    }
}
