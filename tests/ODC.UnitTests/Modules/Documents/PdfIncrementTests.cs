using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// What the incremental update of a PAdES signature may change (review H2, R3-T01) and how a hostile PDF is read
/// (R3-T02). A signature with its invisible field and widget is accepted, as the IIT library writes it; every way of
/// changing what the signed version shows — a redefined content stream or font, another page content, a page added, an
/// annotation or a visible widget drawn over the page, a form value, an action, XFA, another root, a dangling
/// reference, names written with escapes — is refused, and so is a cross-reference that does not list exactly the
/// objects of the update. A PDF too deep, too large or too slow to read is refused as too complex, never by a crash.
/// </summary>
public sealed class PdfIncrementTests
{
    /// <summary>The trailer of the signed version and of its updates.</summary>
    private const string Trailer = "/Root 1 0 R /Info 7 0 R";

    /// <summary>The signed version: one page that says "Pay 100", a text field, the document information.</summary>
    private static readonly string Basis = BasisWith();

    /// <summary>The objects a signer adds at least: the invisible field with its widget and the signature.</summary>
    private static readonly (int Number, string Body)[] Signature =
    [
        (8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /V 9 0 R /P 3 0 R >>"),
        (9, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', 64)}> /M (D:20261206) >>"),
    ];

    /// <summary>The objects the IIT library writes with a signature: the form, the page and the information again.</summary>
    private static readonly (int Number, string Body)[] Signer =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> >>"),
        (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 8 0 R] >>"),
        (7, "<< /Producer (IIT) /ModDate (D:20261206) >>"),
        .. Signature,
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

    /// <summary>The validation data written again after a document time-stamp (object 15), with a store of its own.</summary>
    private static readonly (int Number, string Body)[] StoreAgain =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R 15 0 R] /SigFlags 3 >> /DSS 19 0 R >>"),
        (19, "<< /Type /DSS /Certs [20 0 R] >>"),
        (20, "<< /Length 4 >> stream\nCERT\nendstream"),
    ];

    /// <summary>The appearance of a visible signature, as object 10.</summary>
    private static readonly (int Number, string Body) Appearance = (10, "<< /Type /XObject /Subtype /Form /BBox [0 0 190 50] /Length 3 >> stream\nq Q\nendstream");

    [Fact]
    public void A_signature_with_its_invisible_field_and_widget_is_accepted()
    {
        Assert.Equal(PdfCheck.Accepted, Check(Signer));
        Assert.Equal(PdfCheck.Accepted, Check(Signature));

        // The same update with a cross-reference that lists unchanged objects again at their current place.
        var unchanged = string.Concat(((int[])[2, 4, 5, 6]).Select(n => string.Create(CultureInfo.InvariantCulture, $"{n} 1\n{PdfFixture.OffsetOf(Basis, n):D10} 00000 n \n")));
        Assert.Equal(PdfCheck.Accepted, Check(Signer, entries: unchanged));

        // White space laid out differently changes nothing.
        Assert.Equal(PdfCheck.Accepted, Check([(3, "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>/Annots[6 0 R 8 0 R]>>"), .. Signature]));

        // Some signers write the catalog again with an exact copy of the root of the page tree, or new information.
        Assert.Equal(PdfCheck.Accepted, Check([(1, "<< /Type /Catalog /Pages 11 0 R /AcroForm << /Fields [6 0 R] >> >>"), (11, "<< /Type /Pages /Count 1 /Kids [ 3 0 R ] >>"), .. Signature]));
        Assert.Equal(PdfCheck.Changed, Check([(1, "<< /Type /Catalog /Pages 11 0 R /AcroForm << /Fields [6 0 R] >> >>"), (11, "<< /Type /Pages /Count 2 /Kids [3 0 R 3 0 R] >>"), .. Signature]));
        Assert.Equal(PdfCheck.Accepted, Check([(11, "<< /Producer (IIT) >>"), .. Signature], trailer: "/Root 1 0 R /Info 11 0 R"));
        Assert.Equal(PdfCheck.Changed, Check([(11, "<< /Producer (IIT) /Title (Pay 900) >>"), .. Signature], trailer: "/Root 1 0 R /Info 11 0 R"));

        // A field and its widget as two objects; an appearance on a widget of no size or hidden.
        Assert.Equal(PdfCheck.Accepted, Check(
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 10 0 R] >>"),
            (8, "<< /FT /Sig /T (Signature1) /V 9 0 R /Kids [10 0 R] >>"),
            Signature[1],
            (10, "<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [0 0 0 0] /F 132 /P 3 0 R >>"),
        ]));
        Assert.Equal(PdfCheck.Accepted, Check([.. Widget("/Rect [0 0 0 0] /AP << /N 10 0 R >>"), Appearance]));
        Assert.Equal(PdfCheck.Accepted, Check([.. Widget("/Rect [400 10 590 60] /F 2 /AP << /N 10 0 R >>"), Appearance]));
    }

    [Fact]
    public void The_signature_dictionary_must_be_the_one_whose_range_is_verified()
    {
        var (pdf, range) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer));
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckUpdate(pdf, Basis.Length, range));
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckUpdate(pdf, Basis.Length, range with { FirstLength = range.FirstLength - 1 }));
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckUpdate(pdf, Basis.Length, range with { SecondLength = range.SecondLength + 1 }));

        // No signature at all, or a second one.
        Assert.Equal(PdfCheck.Changed, Check([(11, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Length 3 >> stream\nq Q\nendstream")], signed: false));
        Assert.Equal(PdfCheck.Changed, Check([.. Signature, (11, "<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 10 20 30] /Contents <00> >>")]));
        Assert.Equal(PdfCheck.Changed, Check([.. Signature, (11, "<< /Type /DocTimeStamp /Contents <00> >>")]));
    }

    [Theory]
    [InlineData("a content stream redefined", 4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")]
    [InlineData("a font redefined", 5, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")]
    [InlineData("another page content", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 11 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("other page resources", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 11 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("an annotation drawn over the page", 11, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("an annotation named with escapes", 11, "<< /Type /Annot /S#75btype /FreeT#65xt /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("an annotation listed on the page", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 11 0 R] >>")]
    [InlineData("an annotation taken off the page", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [] >>")]
    [InlineData("a form value changed", 6, "<< /FT /Tx /T (Amount) /V (900) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>")]
    [InlineData("a page added", 2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>")]
    [InlineData("a page of its own", 11, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>")]
    [InlineData("a page named with escapes", 11, "<< /Type /Pag#65 /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>")]
    [InlineData("a text field of its own", 11, "<< /FT /Tx /T (Total) /V (900) /Type /Annot /Subtype /Widget /Rect [10 40 90 60] >>")]
    [InlineData("a widget of the signed text field", 11, "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /Rect [0 0 0 0] /P 3 0 R >>")]
    [InlineData("an action on opening", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /OpenAction << /S /JavaScript /JS (app.alert(1)) >> >>")]
    [InlineData("optional content switched", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /OCProperties << /OCGs [11 0 R] /D << /OFF [11 0 R] >> >> >>")]
    [InlineData("an XFA form", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] /XFA 11 0 R >> >>")]
    [InlineData("fields drawn again by the viewer", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] /NeedAppearances true >> >>")]
    [InlineData("a new catalog with other pages", 12, "<< /Type /Catalog /Pages 11 0 R >>")]
    [InlineData("the information turned into a font", 7, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")]
    [InlineData("a visible signature over the page", 8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 595 842] /F 4 /V 9 0 R /P 3 0 R /AP << /N 11 0 R >> >>")]
    [InlineData("a signature widget with a background", 8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /F 4 /V 9 0 R /P 3 0 R /MK << /BG [1 1 1] >> >>")]
    [InlineData("a signature widget with an action", 8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /V 9 0 R /P 3 0 R /A << /S /JavaScript /JS (app.alert(1)) >> >>")]
    [InlineData("a signature field whose value is no signature", 8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /V 5 0 R /P 3 0 R >>")]
    public void An_update_that_changes_what_the_document_shows_is_refused(string change, int number, string body)
    {
        // The object the change refers to as 11; each is harmless on its own, so only the change itself is refused.
        (int, string)[] extra = change switch
        {
            "another page content" => [(11, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")],
            "other page resources" => [(11, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")],
            "optional content switched" => [(11, "<< /Type /OCG /Name (Amount) >>")],
            "an XFA form" => [(11, "<< /Length 5 >> stream\n<xdp>\nendstream")],
            "a visible signature over the page" => [Appearance with { Number = 11 }],
            _ => [],
        };
        Assert.True(Check([.. extra, .. Signature]) == PdfCheck.Accepted, change);

        Assert.Equal(PdfCheck.Changed, Check([(number, body), .. extra, .. Signature.Where(o => o.Number != number)]));
    }

    [Fact]
    public void The_trailer_keeps_the_root_and_the_encryption()
    {
        Assert.Equal(PdfCheck.Changed, Check([(11, "<< /Pages 2 0 R >>"), .. Signature], trailer: "/Root 11 0 R /Info 7 0 R"));
        Assert.Equal(PdfCheck.Changed, Check([(11, "<< /Filter /Standard /V 1 >>"), .. Signature], trailer: $"{Trailer} /Encrypt 11 0 R"));
        Assert.Equal(PdfCheck.Changed, Check(Signature, trailer: "/Root 3 0 R"));
    }

    [Fact]
    public void A_new_object_the_signed_version_already_refers_to_is_refused()
    {
        // The signed version names a font 20 it does not define: a viewer shows nothing, until an update defines it.
        var basis = BasisWith(resources: "/Font << /F1 5 0 R /F2 20 0 R >>");
        Assert.Equal(PdfCheck.Accepted, Check([(21, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(20, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), .. Signature], basis: basis));
    }

    [Fact]
    public void An_unsigned_signature_field_of_the_signed_version_may_only_get_its_value()
    {
        var basis = BasisWith(field: "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /P 3 0 R >>");
        Assert.Equal(PdfCheck.Accepted, Check([(6, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /P 3 0 R /V 9 0 R >>"), Signature[1]], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(6, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 595 842] /F 132 /P 3 0 R /V 9 0 R >>"), Signature[1]], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(6, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /P 3 0 R /V 5 0 R >>"), Signature[1]], basis: basis));
    }

    [Fact]
    public void A_name_written_twice_in_one_dictionary_is_not_read()
    {
        // "/Content#73" is "/Contents" again: a reader that kept either one would see another page.
        Assert.Equal(PdfCheck.Malformed, Check([(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] /Content#73 11 0 R >>"), .. Signature]));
        Assert.Equal(PdfCheck.Malformed, Check([(8, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /Rect [0 0 595 842] /F 132 /V 9 0 R >>"), Signature[1]]));
        Assert.Equal(PdfCheck.Malformed, Check([(11, "<< /Type /Font /Subtype /Type1 /BaseFont /A#00B >>"), .. Signature]));
    }

    [Fact]
    public void A_cross_reference_must_list_exactly_the_objects_of_the_update()
    {
        // A signed version that was itself updated: the second definition of the content stream is the current one.
        var basis = PdfFixture.Append(Basis, Trailer, [(4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 200) Tj ET\nendstream")]);
        var older = Basis.IndexOf("\n4 0 obj", StringComparison.Ordinal) + 1;
        var current = PdfFixture.OffsetOf(basis, 4);

        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: basis, entries: Entry(4, current)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: basis, entries: Entry(4, older)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, entries: Entry(4, PdfFixture.OffsetOf(Basis, 5))));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, entries: "4 1\n0000000000 65535 f \n"));

        // An object the cross-reference does not list, or one it lists in another stream's data.
        Assert.Equal(PdfCheck.Malformed, Unlisted(11));
        var hidden = PdfFixture.Append(Basis, Trailer, [(11, "<< /Length 64 >> stream\n" + "3 0 obj << /Type /Page /Parent 2 0 R /Contents 4 0 R >> endobj".PadRight(64) + "\nendstream"), .. Signature]);
        var inside = hidden.IndexOf("3 0 obj", PdfFixture.OffsetOf(hidden, 11), StringComparison.Ordinal);
        var hiddenPage = PdfFixture.Append(Basis, Trailer, [(11, "<< /Length 64 >> stream\n" + "3 0 obj << /Type /Page /Parent 2 0 R /Contents 4 0 R >> endobj".PadRight(64) + "\nendstream"), .. Signature], Entry(3, inside));
        Assert.Equal(PdfCheck.Malformed, Read(hiddenPage, Basis.Length));

        // A number defined twice in one revision, a /Prev or startxref that names another section, no table at all.
        Assert.Equal(PdfCheck.Malformed, Check([(11, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), (11, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"), .. Signature]));
        var signed = PdfFixture.Append(Basis, Trailer, Signature);
        Assert.Equal(PdfCheck.Malformed, Read(Regex.Replace(signed, @"/Prev \d+", "/Prev 9"), Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(Regex.Replace(signed, @"startxref\n(\d+)\n%%EOF\n$", "startxref\n9\n%%EOF\n"), Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(signed[..signed.LastIndexOf("xref\n", StringComparison.Ordinal)], Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(signed + "%%EOF\n12 0 obj << >> endobj\n", Basis.Length));

        // A signed version that cannot be read through its own cross-reference.
        Assert.Equal(PdfCheck.Malformed, Read(signed.Replace("startxref\n", "startxref\n1", StringComparison.Ordinal), Basis.Length));
        var loop = PdfFixture.Append(Basis, Trailer, [(4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 200) Tj ET\nendstream")]);
        loop = loop.Replace(string.Create(CultureInfo.InvariantCulture, $"/Prev {PdfFixture.StartXref(Basis)}"), string.Create(CultureInfo.InvariantCulture, $"/Prev {PdfFixture.StartXref(loop)}"), StringComparison.Ordinal);
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: loop));
    }

    [Fact]
    public void An_update_written_with_compressed_objects_is_checked_too()
    {
        var page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 8 0 R] >>";
        Assert.Equal(PdfCheck.Accepted, Read(Compressed(page), Basis.Length));
        Assert.Equal(PdfCheck.Changed, Read(Compressed(page.Replace("/Contents 4 0 R", "/Contents 9 0 R", StringComparison.Ordinal)), Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(Compressed(page, listed: false), Basis.Length));
    }

    [Fact]
    public void The_validation_data_of_a_long_term_signature_may_follow_the_signed_bytes()
    {
        var (pdf, signedLength, range) = Validated(LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckUpdate(pdf, Basis.Length, range));

        using var inspection = new PdfInspection(PdfLimits.Default);
        Assert.Equal((PdfCheck.Accepted, PdfPart.ValidationData), Verdict(inspection.Check(pdf, Basis.Length, range)));
        Assert.Equal((PdfCheck.Changed, PdfPart.ValidationData), Verdict(inspection.Check(Validated([.. LongTerm, (15, "<< /Type /Page /Parent 2 0 R >>")]).Pdf, Basis.Length, range)));
    }

    [Theory]
    [InlineData("the catalog with an action on opening", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R /OpenAction 15 0 R >>")]
    [InlineData("the catalog with other pages", 1, "<< /Type /Catalog /Pages 15 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>")]
    [InlineData("the catalog with another form", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 /NeedAppearances true >> /DSS 11 0 R >>")]
    [InlineData("a content stream redefined", 4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")]
    [InlineData("a page redefined", 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>")]
    [InlineData("a page of its own", 15, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >>")]
    [InlineData("an annotation of its own", 15, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("a field of its own", 15, "<< /FT /Sig /T (Signature2) /Rect [0 0 0 0] >>")]
    [InlineData("another signature", 15, "<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 0 0 0] /Contents <00> >>")]
    public void Validation_data_that_changes_anything_else_is_refused(string change, int number, string body)
    {
        Assert.True(PdfIncrement.CheckValidationData(Validated(LongTerm).Pdf, Validated(LongTerm).SignedLength) == PdfCheck.Accepted, change);

        var (pdf, signedLength, _) = Validated([.. LongTerm.Where(o => o.Number != number), (number, body)]);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(pdf, signedLength));
    }

    [Fact]
    public void Document_time_stamps_may_follow_the_signed_bytes_with_their_validation_data()
    {
        // B-LTA as the IIT library writes it: the validation data, a document time-stamp with its invisible field, the
        // validation data again; the time-stamp's range covers everything before it.
        var (pdf, range) = LongTermFile(LongTerm, Stamp(15), StoreAgain);
        var (verdict, _, stamps) = Inspect(pdf, range);
        Assert.Equal(PdfCheck.Accepted, verdict);
        var stamp = Assert.Single(stamps);
        Assert.Equal(LongTermFile(LongTerm, Stamp(15)).Pdf.Length, stamp.End);
        Assert.Equal((byte)'<', pdf[stamp.FirstLength]);

        // A time-stamp right after the signed bytes; two time-stamps, each over the one before.
        Assert.Single(Inspect(LongTermFile(Stamp(15, dss: string.Empty)).Pdf, range).Stamps);
        var (twice, _) = LongTermFile(LongTerm, Stamp(15), StoreAgain, Stamp(21, "6 0 R 8 0 R 15 0 R", " /DSS 19 0 R"));
        var both = Inspect(twice, range);
        Assert.Equal(PdfCheck.Accepted, both.Verdict);
        Assert.Equal(2, both.Stamps.Count);
        Assert.Equal(twice.Length, both.Stamps[1].End);
    }

    [Theory]
    [InlineData("a visible widget", 15, "<< /FT /Sig /T (Timestamp15) /Type /Annot /Subtype /Widget /Rect [0 0 595 842] /F 4 /V 16 0 R /P 3 0 R /AP << /N 4 0 R >> >>")]
    [InlineData("an action on the widget", 15, "<< /FT /Sig /T (Timestamp15) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /V 16 0 R /P 3 0 R /A << /S /JavaScript /JS (app.alert(1)) >> >>")]
    [InlineData("a content stream redefined", 4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")]
    [InlineData("an annotation drawn over the page", 21, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) /P 3 0 R >>")]
    [InlineData("the catalog with an action on opening", 1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R 15 0 R] /SigFlags 3 >> /DSS 11 0 R /OpenAction 21 0 R >>")]
    [InlineData("a signature of the time-stamp's sub-filter", 16, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 {PdfFixture.ByteRange} /Contents <00000000> >>")]
    [InlineData("a time-stamp of another sub-filter", 16, $"<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <00000000> >>")]
    [InlineData("a second time-stamp in the update", 21, "<< /Type /DocTimeStamp /SubFilter /ETSI.RFC3161 /ByteRange [0 1 2 3] /Contents <00> >>")]
    public void A_document_time_stamp_that_changes_anything_else_is_refused(string change, int number, string body)
    {
        var (accepted, range) = LongTermFile(LongTerm, Stamp(15));
        Assert.True(Inspect(accepted, range).Verdict == PdfCheck.Accepted, change);

        var (pdf, _) = LongTermFile(LongTerm, [.. Stamp(15).Where(o => o.Number != number), (number, body)]);
        Assert.Equal((PdfCheck.Changed, PdfPart.TimeStamp), Verdict(Inspect(pdf, range)));
    }

    [Fact]
    public void A_document_time_stamp_must_cover_everything_before_it_and_be_no_signature()
    {
        var (pdf, range) = LongTermFile(LongTerm, Stamp(15));
        var text = Encoding.Latin1.GetString(pdf);
        var at = text.LastIndexOf("/ByteRange [0 ", StringComparison.Ordinal);

        // A range that leaves out the start of the file, or the end of the time-stamp's update.
        var notFromTheStart = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), "/ByteRange [1 ", text.AsSpan(at + "/ByteRange [0 ".Length)));
        Assert.Equal((PdfCheck.Changed, PdfPart.TimeStamp), Verdict(Inspect(notFromTheStart, range)));
        var length = text.Substring(at + 36, 10);
        var shorter = string.Create(CultureInfo.InvariantCulture, $"{int.Parse(length, CultureInfo.InvariantCulture) - 20:D10}");
        var notToTheEnd = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at + 36), shorter, text.AsSpan(at + 46)));
        Assert.NotEqual(PdfCheck.Accepted, Inspect(notToTheEnd, range).Verdict);

        // A signature after the signed bytes is a second signer, not a time-stamp.
        var (second, _) = LongTermFile(LongTerm, [.. Stamp(15).Where(o => o.Number != 16), (16, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <00000000> >>")]);
        Assert.Equal((PdfCheck.Changed, PdfPart.Signers), Verdict(Inspect(second, range)));

        // Validation data before the time-stamp is checked as such.
        var (changed, _) = LongTermFile([.. LongTerm, (21, "<< /Type /Page /Parent 2 0 R >>")], Stamp(15));
        Assert.Equal((PdfCheck.Changed, PdfPart.ValidationData), Verdict(Inspect(changed, range)));
    }

    [Fact]
    public void Validation_data_must_keep_the_catalog_as_the_root()
    {
        var (_, signedLength, _) = Validated(LongTerm);
        var signed = Signed();
        var other = PdfFixture.Append(signed, "/Root 11 0 R /Info 7 0 R", [(11, "<< /Pages 2 0 R >>")]);

        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(other), signedLength));
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(signed), signed.Length));
    }

    [Theory]
    [InlineData("[", "]")]
    [InlineData("<< /A ", ">>")]
    [InlineData("[ << /A ", ">> ]")]
    public void A_deeply_nested_pdf_is_refused_without_a_crash(string open, string close)
    {
        // 300 000 levels overflowed the stack of the recursive reader and killed the process (R3-T02).
        const int Levels = 300_000;
        var deep = string.Concat(Enumerable.Repeat(open, Levels)) + string.Concat(Enumerable.Repeat(close, Levels));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, deep), .. Signature]));

        // In the signed version, in a stream of the update and without its closing brackets too.
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, basis: BasisWith(font: deep)));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, string.Concat(Enumerable.Repeat(open, Levels))), .. Signature]));

        // What real documents nest is read.
        const int Shallow = 20;
        var shallow = string.Concat(Enumerable.Repeat(open, Shallow)) + "0 " + string.Concat(Enumerable.Repeat(close, Shallow));
        Assert.Equal(PdfCheck.Accepted, Check([(11, shallow), .. Signature]));
    }

    [Fact]
    public void A_compressed_stream_inflates_only_up_to_its_limits()
    {
        // 20 MB of zeros in 20 KB: an object stream and a cross-reference stream that would fill the memory.
        var bomb = PdfFixture.Flate(new byte[20 * 1024 * 1024]);
        Assert.Equal(PdfCheck.TooComplex, Check([(11, PdfFixture.Stream("/Type /ObjStm /N 1 /First 5 /Filter /FlateDecode", bomb)), .. Signature]));
        var table = PdfFixture.Stream(string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /W [1 4 2] /Size 13 /Prev {PdfFixture.StartXref(Basis)} /Root 1 0 R /Filter /FlateDecode"), bomb);
        Assert.Equal(PdfCheck.TooComplex, Read(Basis + "12 0 obj\n" + table + "\nendobj\nstartxref\n" + Basis.Length.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n", Basis.Length));

        // Each stream within its limit, both together over the limit of the whole check.
        var limits = PdfLimits.Default with { MaxStreamBytes = 1_000, MaxDecodedBytes = 1_500 };
        (int, string) Packed(int container, int number) => (container, PdfFixture.Stream(
            "/Type /ObjStm /N 1 /First 6 /Filter /FlateDecode",
            PdfFixture.Flate(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{number} 0  << /Pad ({new string('x', 800)}) >>")))));
        Assert.Equal(PdfCheck.TooComplex, Check([Packed(20, 11), Packed(21, 12), .. Signature], limits: limits));
        Assert.NotEqual(PdfCheck.TooComplex, Check([Packed(20, 11), .. Signature], limits: limits));
        Assert.Equal(PdfCheck.TooComplex, Check([(20, PdfFixture.Stream("/Type /ObjStm /N 1 /First 6 /Filter /FlateDecode", PdfFixture.Flate(new byte[1_001]))), .. Signature], limits: limits));
    }

    [Fact]
    public void A_pdf_with_too_many_values_sections_or_steps_is_refused()
    {
        var numbers = "[" + string.Join(' ', Enumerable.Range(0, 5_000)) + "]";
        Assert.Equal(PdfCheck.Accepted, Check([(11, numbers), .. Signature]));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, numbers), .. Signature], limits: PdfLimits.Default with { MaxContainerItems = 1_000 }));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, numbers), .. Signature], limits: PdfLimits.Default with { MaxValues = 1_000 }));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, numbers), .. Signature], limits: PdfLimits.Default with { Deadline = TimeSpan.Zero }));

        var revisions = PdfFixture.Append(PdfFixture.Append(Basis, Trailer, [(4, "<< /Length 0 >> stream\n\nendstream")]), Trailer, [(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")]);
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: revisions));
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, basis: revisions, limits: PdfLimits.Default with { MaxSections = 2 }));
    }

    [Fact]
    public void Cross_reference_streams_cost_memory_per_number_never_per_section()
    {
        // Twelve cross-reference streams of one-byte rows, 350 000 numbers each, in a few kilobytes: each section kept
        // its entries until all were merged, gigabytes for one check (review R3-Q01). The rows are counted for the
        // whole check, and the file keeps one entry per distinct number.
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, basis: XrefStreams(12, 350_000, sameNumbers: true)));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 200L * 1024 * 1024);

        // Two such sections are read; three of distinct numbers name more objects than a file may have, and one
        // section over the limit is refused before its rows are read.
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: XrefStreams(2, 350_000, sameNumbers: true)));
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, basis: XrefStreams(3, 200_000, sameNumbers: false)));
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, basis: XrefStreams(1, 600_000, sameNumbers: true)));
    }

    [Fact]
    public void Subsections_of_one_section_may_not_overlap()
    {
        Assert.Equal(PdfCheck.Accepted, Check(Signature, entries: Entry(4, PdfFixture.OffsetOf(Basis, 4)) + Entry(5, PdfFixture.OffsetOf(Basis, 5))));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, entries: Entry(4, PdfFixture.OffsetOf(Basis, 4)) + Entry(4, PdfFixture.OffsetOf(Basis, 4))));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, entries: string.Create(CultureInfo.InvariantCulture, $"4 2\n{PdfFixture.OffsetOf(Basis, 4):D10} 00000 n \n{PdfFixture.OffsetOf(Basis, 5):D10} 00000 n \n") + Entry(5, PdfFixture.OffsetOf(Basis, 5))));
    }

    [Fact]
    public void The_deadline_counts_the_bytes_a_scan_passes_over()
    {
        // A few objects with a long comment: few steps, so the clock was never read (review R3-Q02).
        (int, string)[] commented = [(11, "<< /Type /Font %" + new string('x', 2_000_000) + "\n/Subtype /Type1 /BaseFont /Symbol >>"), .. Signature];
        Assert.Equal(PdfCheck.Accepted, Check(commented));
        Assert.Equal(PdfCheck.TooComplex, Check(commented, limits: PdfLimits.Default with { Deadline = TimeSpan.Zero }));
    }

    [Fact]
    public void Objects_laid_over_one_another_are_refused_within_little_memory()
    {
        // A hundred pages, each written inside a literal string of the one before, all holding one content of 4 MB: an
        // update that redefines an array made the check build every page, 100 × 4 MB of strings (review R3-V01: an
        // 8 MB file took 1.4 GB). An entry that points inside another object is refused now, after one page at most.
        var basis = OverlappingPages(100, 4 * 1024 * 1024);
        var (pdf, range) = PdfFixture.Sign(PdfFixture.Append(basis, Trailer, [(10, "[1 2 3 4]"), .. Signature]));

        // The same check of a small file first, on a budget of its own: what the first check of a process allocates
        // once (types, static data, pooled buffers) is no part of the measure, so the test passes whichever test runs
        // before it, alone too (review R7-W03).
        var small = OverlappingPages(3, 1_000);
        var (warm, warmRange) = PdfFixture.Sign(PdfFixture.Append(small, Trailer, [(10, "[1 2 3 4]"), .. Signature]));
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckUpdate(warm, small.Length, warm.Length, warmRange, new PdfBudget(PdfLimits.Default)));

        var budget = new PdfBudget(PdfLimits.Default);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckUpdate(pdf, basis.Length, pdf.Length, range, budget));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 64L * 1024 * 1024);

        // The reference scan meets the overlap too, without building anything.
        (pdf, range) = PdfFixture.Sign(PdfFixture.Append(basis, Trailer, Signature));
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckUpdate(pdf, basis.Length, pdf.Length, range, new PdfBudget(PdfLimits.Default)));

        // The same pages one after another are read.
        var apart = OverlappingPages(3, 1_000, nested: false);
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: apart));
        Assert.Equal(PdfCheck.Changed, Check([(10, "[1 2 3 4]"), .. Signature], basis: apart));
    }

    [Fact]
    public void The_bytes_of_the_strings_a_check_builds_are_bounded()
    {
        (int, string)[] padded = [(11, "<< /Type /Font /Pad (" + new string('x', 2_000) + ") /Hex <" + new string('0', 2_000) + "> >>"), .. Signature];
        Assert.Equal(PdfCheck.Accepted, Check(padded));
        Assert.Equal(PdfCheck.TooComplex, Check(padded, limits: PdfLimits.Default with { MaxStringBytes = 3_000 }));

        // Names count too.
        Assert.Equal(PdfCheck.TooComplex, Check([(11, "<< /" + new string('N', 4_000) + " 1 >>"), .. Signature], limits: PdfLimits.Default with { MaxStringBytes = 3_000 }));
    }

    [Fact]
    public void A_check_builds_each_object_of_its_file_once()
    {
        var (pdf, _) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signature));
        var budget = new PdfBudget(PdfLimits.Default);

        // The signed version and the whole file share the page: it is built once for the check.
        var page = PdfFile.Read(pdf, Basis.Length, budget).Get(3);
        Assert.Same(page, PdfFile.Read(pdf, pdf.Length, budget).Get(3));
        Assert.NotSame(page, PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).Get(3));

        // An object is taken again only by a reading that reads it the same: one that ends inside it does not, and one
        // that goes on after an object ending at the first reading's end may read its last token longer.
        var cache = new PdfObjectCache();
        var inside = new PdfObject(1, 0, PdfValue.Null) { End = 90 };
        cache.Keep(pdf, 10, 100, inside);
        Assert.Same(inside, cache.Find(pdf, 10, 100));
        Assert.Same(inside, cache.Find(pdf, 10, 200));
        Assert.Null(cache.Find(pdf, 10, 80));
        Assert.Null(cache.Find([.. pdf], 10, 100));
        var atTheEnd = new PdfObject(1, 0, PdfValue.Null) { End = 100 };
        cache.Keep(pdf, 20, 100, atTheEnd);
        Assert.Same(atTheEnd, cache.Find(pdf, 20, 100));
        Assert.Null(cache.Find(pdf, 20, 200));
    }

    [Fact]
    public void A_startxref_hidden_in_a_comment_after_the_signed_bytes_is_refused()
    {
        // Validation data whose certificate's data holds a revision that changes the page's content, and a comment at
        // the end naming it: viewers search the file backwards for startxref, so they show "Pay 900" (review R6-V01).
        var (validated, _, range) = Validated(LongTerm);
        var signed = Encoding.Latin1.GetString(validated);
        var (hidden, xref) = HiddenRevision(signed);
        var pdf = Encoding.Latin1.GetBytes(hidden + string.Create(CultureInfo.InvariantCulture, $"% startxref {xref}\n%%EOF\n"));

        var viewer = PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default));
        Assert.Contains("Pay 900", Encoding.Latin1.GetString(viewer.Decode(viewer.Get(4)!)), StringComparison.Ordinal);
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(pdf, range)));

        // Without the comment no viewer reaches the hidden revision: it is nothing but a certificate's data.
        Assert.Equal((PdfCheck.Accepted, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(hidden), range)));

        // A comment between startxref and its offset, a comment naming startxref anywhere after the signed bytes.
        var last = signed.LastIndexOf("startxref\n", StringComparison.Ordinal);
        var commented = Encoding.Latin1.GetBytes(string.Concat(signed.AsSpan(0, last), "startxref % 9\n", signed.AsSpan(last + "startxref\n".Length)));
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(commented, range)));
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(signed + "% the startxref is 9\n"), range)));

        // Any comment after the last %%EOF is refused too now: the file ends with startxref, its offset and %%EOF
        // (review R3-W03).
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(signed + "% a comment\n"), range)));
        Assert.Equal((PdfCheck.Accepted, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(signed + "\r\n"), range)));

        // A file whose last %%EOF comes before its last startxref: a reader that looks back from %%EOF takes another.
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(signed[..^"%%EOF\n".Length]), range)));
    }

    [Fact]
    public void A_startxref_hidden_in_a_comment_of_the_signature_update_is_refused()
    {
        var update = Signed();
        Assert.Equal(PdfCheck.Accepted, Read(update, Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(update + "% a comment\n", Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(update + "% startxref 9\n", Basis.Length));
        var eof = update.LastIndexOf("%%EOF\n", StringComparison.Ordinal);
        Assert.Equal(PdfCheck.Malformed, Read(string.Concat(update.AsSpan(0, eof), "%%EOF startxref 9\n", update.AsSpan(eof + "%%EOF\n".Length)), Basis.Length));
    }

    [Fact]
    public void A_stream_length_that_names_a_stream_is_refused_without_a_crash()
    {
        // A /Length naming its own stream, a length that is a stream, two streams naming each other's lengths, a chain of
        // three: resolving a length read the stream it named, whose length it resolved again, until the stack overflowed
        // and the process ended for every organization (review R3-W01: a PDF of 667 bytes). Each object is read when an
        // update defines it again.
        const string Content = "BT /F1 12 Tf (Pay 100) Tj ET";
        (int Number, string Body)[] pay900 = [(4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream")];
        (int Number, string Body)[][] lengths =
        [
            [(4, $"<< /Length 4 0 R >> stream\n{Content}\nendstream")],
            [(4, $"<< /Length 11 0 R >> stream\n{Content}\nendstream"), (11, "<< /Length 2 >> stream\n29\nendstream")],
            [(4, $"<< /Length 11 0 R >> stream\n{Content}\nendstream"), (11, "<< /Length 4 0 R >> stream\n29\nendstream")],
            [(4, $"<< /Length 11 0 R >> stream\n{Content}\nendstream"), (11, "<< /Length 12 0 R >> stream\n29\nendstream"), (12, "<< /Length 11 0 R >> stream\n29\nendstream")],
        ];
        foreach (var objects in lengths)
        {
            // In the signed version; in the signature's update (which must write its lengths directly); in the update of
            // a signature that validation data follow, read as the version they update.
            Assert.Equal(PdfCheck.Malformed, Check([.. pay900, .. Signature], basis: BasisOf(objects)));
            Assert.Equal(PdfCheck.Malformed, Check([.. objects, .. Signature]));
            Assert.Equal(PdfCheck.Malformed, AfterSigning(objects, pay900));
        }

        // A length that is an integer object is read, in the signed version and in the signature's update.
        (int Number, string Body)[] integer = [(4, $"<< /Length 11 0 R >> stream\n{Content}\nendstream"), (11, "29")];
        Assert.Equal(PdfCheck.Changed, Check([.. pay900, .. Signature], basis: BasisOf(integer)));
        Assert.Equal(PdfCheck.Changed, AfterSigning(integer, pay900));
    }

    [Fact]
    public void The_rules_count_their_comparisons_and_the_revisions_are_bounded()
    {
        // Validation data writing a catalog of 5 000 entries again in each of 30 revisions: the rules compared every
        // entry of every revision outside the deadline, and the revisions had no limit (review R3-W02: 10 000 revisions
        // of a dictionary of 10 000 keys held a core for tens of minutes). Every comparison counts now.
        const int Keys = 5_000, Revisions = 30;
        var extra = string.Concat(Enumerable.Range(0, Keys).Select(static k => string.Create(CultureInfo.InvariantCulture, $" /K{k} {k}")));
        var catalog = $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >>{extra} >>";
        var basis = BasisOf([(1, catalog)]);
        var text = basis;
        for (var i = 0; i < Revisions; i++)
        {
            text = PdfFixture.Append(text, Trailer, [(1, catalog)]);
        }

        var pdf = Encoding.Latin1.GetBytes(text);
        var reading = new PdfBudget(PdfLimits.Default);
        PdfUpdate.Read(pdf, basis.Length, pdf.Length, PdfFile.Read(pdf, basis.Length, reading), reading);
        var check = new PdfBudget(PdfLimits.Default);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, basis.Length, pdf.Length, check));
        Assert.InRange(check.Units - reading.Units, (long)Revisions * Keys * 64, long.MaxValue);

        // A comparison alone spends the deadline.
        var entries = Enumerable.Range(0, 100_000).ToDictionary(static k => k.ToString(CultureInfo.InvariantCulture), static k => PdfValue.NumberOf(k, isInteger: true), StringComparer.Ordinal);
        var late = new PdfBudget(PdfLimits.Default with { Deadline = TimeSpan.Zero });
        var exception = Assert.Throws<PdfStructureException>(() => PdfValue.Same(PdfValue.DictionaryOf(entries), PdfValue.DictionaryOf(new(entries, StringComparer.Ordinal)), late));
        Assert.True(exception.TooComplex);

        // The update may have forty revisions, not one more; a smaller limit holds too.
        string Revised(int count)
        {
            var revised = Basis;
            for (var i = 0; i < count; i++)
            {
                revised = PdfFixture.Append(revised, Trailer, [(30 + i, "<< /Length 4 >> stream\nCERT\nendstream")]);
            }

            return revised;
        }

        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(Revised(40)), Basis.Length));
        Assert.Equal(PdfCheck.TooComplex, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(Revised(41)), Basis.Length));
        var four = Encoding.Latin1.GetBytes(Revised(4));
        Assert.Equal(PdfCheck.TooComplex, PdfIncrement.CheckValidationData(four, Basis.Length, four.Length, new PdfBudget(PdfLimits.Default with { MaxRevisions = 3 })));
    }

    [Fact]
    public void A_file_must_begin_and_end_as_every_viewer_reads_it()
    {
        var signed = Signed();
        Assert.Equal(PdfCheck.Accepted, Read(signed + "\n \r\n", Basis.Length));

        // After the last startxref only its offset, %%EOF and white space, the keyword within the last kilobyte: PDFium
        // looks for it only near the end and rebuilds the cross-reference from the objects when it finds none there
        // (review R3-W03).
        Assert.Equal(PdfCheck.Malformed, Read(signed + "% a comment\n", Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(signed + "%%EOF\n", Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(signed + new string(' ', PdfUpdate.TailLength), Basis.Length));

        // The header at the first byte: a viewer that finds it further on counts every offset from there.
        Assert.Equal(PdfCheck.Malformed, Read("\n%PDF-1.7" + signed["%PDF-1.7\n".Length..], Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read("%XDF-1.7" + signed["%PDF-1.7".Length..], Basis.Length));

        // A first object saying the file is linearized to its whole length: pdf.js reads the cross-reference after it
        // instead of the last one. A linearization the update left behind (its /L shorter than the file, as after any
        // update) is ignored by every viewer, and such a document is signed as usual.
        const string Placeholder = "/L 0000000000";
        var linearized = BasisOf([], first: (99, $"<< /Linearized 1 {Placeholder} /O 3 /E 0 /N 1 /T 0 /H [0 0] >>"));
        var whole = Encoding.Latin1.GetString(PdfFixture.Sign(PdfFixture.Append(linearized, Trailer, Signer)).Pdf);
        string Length(int length) => string.Create(CultureInfo.InvariantCulture, $"/L {length:D10}");
        Assert.Equal(PdfCheck.Accepted, Read(whole.Replace(Placeholder, Length(linearized.Length), StringComparison.Ordinal), linearized.Length));
        Assert.Equal(PdfCheck.Malformed, Read(whole.Replace(Placeholder, Length(whole.Length), StringComparison.Ordinal), linearized.Length));
    }

    [Fact]
    public void What_a_check_keeps_is_bounded_together()
    {
        // Each limit bounded one kind, together they reached hundreds of megabytes, and the reference scan counted
        // without a limit of its own (review R3-W04). Values, strings, entries and references count against one bound.
        var numbers = "[" + string.Join(' ', Enumerable.Range(0, 5_000)) + "]";
        (int, string)[] padded = [(11, "<< /Type /Font /Pad (" + new string('x', 40_000) + ") >>"), .. Signature];
        Assert.Equal(PdfCheck.Accepted, Check([(11, numbers), .. Signature]));
        Assert.Equal(PdfCheck.Accepted, Check(padded));
        Assert.Equal(PdfCheck.TooComplex, Check([(11, numbers), .. Signature], limits: PdfLimits.Default with { MaxMemoryBytes = 500_000 }));
        Assert.Equal(PdfCheck.TooComplex, Check(padded, limits: PdfLimits.Default with { MaxMemoryBytes = 40_000 }));
        Assert.Equal(PdfCheck.TooComplex, Check(Signature, limits: PdfLimits.Default with { MaxReferences = 5 }));

        // An object stream whose /N claims more objects than its header can hold is refused before its pairs are kept
        // (each pair takes at least four bytes of the header).
        var page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R 8 0 R] >>";
        var compressed = Compressed(page);
        Assert.Equal(PdfCheck.Accepted, Read(compressed, Basis.Length));
        Assert.Equal(PdfCheck.Malformed, Read(compressed.Replace("/Type /ObjStm /N 1 ", "/Type /ObjStm /N 9 ", StringComparison.Ordinal), Basis.Length));
    }

    [Fact]
    public void The_metadata_may_change_only_its_dates_and_tools()
    {
        // The signed version with XMP metadata (object 25); a signer's tool writes it again with new dates.
        var basis = PdfFixture.Write(
            Trailer,
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /Metadata 25 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>"),
            (4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
            (5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (6, "<< /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>"),
            (7, "<< /Producer (Word) /ModDate (D:20261201) >>"),
            (25, Metadata("Pay 100", "2026-12-01", dateAsElement: false)));

        Assert.Equal(PdfCheck.Accepted, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false)), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Accepted, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: true)), .. Signature], basis: basis));

        // Another title (review R3-Q04: the whole stream could be replaced), or metadata that is no XML any more.
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 900", "2026-12-06", dateAsElement: false)), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, PdfFixture.Stream("/Type /Metadata /Subtype /XML", "Pay 900"u8.ToArray())), .. Signature], basis: basis));

        // A history of saves may be written, with its events as elements or as attributes.
        const string History = "<xmpMM:History xmlns:xmpMM=\"http://ns.adobe.com/xap/1.0/mm/\" xmlns:stEvt=\"http://ns.adobe.com/xap/1.0/sType/ResourceEvent#\"><rdf:Seq>{0}</rdf:Seq></xmpMM:History>";
        var saved = string.Format(CultureInfo.InvariantCulture, History, "<rdf:li rdf:parseType=\"Resource\"><stEvt:action>saved</stEvt:action><stEvt:when>2026-12-06</stEvt:when></rdf:li>");
        var savedAsAttributes = string.Format(CultureInfo.InvariantCulture, History, "<rdf:li><rdf:Description stEvt:action=\"saved\" stEvt:when=\"2026-12-06\"/></rdf:li>");
        Assert.Equal(PdfCheck.Accepted, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, history: saved)), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Accepted, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, history: savedAsAttributes)), .. Signature], basis: basis));

        // A title nested inside a property that may change (review R3-V05): as an element in the date, as an attribute
        // or an element of an event of the history; any other attribute or element there.
        var title = "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Pay 900</rdf:li></rdf:Alt></dc:title>";
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: true, inDate: title)), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, history: string.Format(CultureInfo.InvariantCulture, History, "<rdf:li><rdf:Description stEvt:action=\"saved\" dc:title=\"Pay 900\"/></rdf:li>"))), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, history: string.Format(CultureInfo.InvariantCulture, History, "<rdf:li rdf:parseType=\"Resource\">" + title + "</rdf:li>"))), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: true, inDate: "<rdf:Description rdf:about=\"\"/>")), .. Signature], basis: basis));

        // A property that may change is one only where properties stand (review R3-V05, the nested case): a date or a
        // tool written inside the title, as an element or as an attribute, is part of the title and compared with it.
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100<xmp:ModifyDate>Pay 900</xmp:ModifyDate>", "2026-12-06", dateAsElement: false)), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, titleAttributes: " xmp:CreatorTool=\"Pay 900\"")), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, liAttributes: " xmp:ModifyDate=\"Pay 900\"")), .. Signature], basis: basis));

        // A changing attribute of the description of rdf:RDF is still the property itself.
        Assert.Equal(PdfCheck.Accepted, Check([(25, Metadata("Pay 100", "2026-12-07", dateAsElement: false)), .. Signature], basis: basis));

        // The stream's dictionary keeps its entries: no other subtype, no metadata of the metadata.
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, dictionary: "/Type /Metadata /Subtype /Other")), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Changed, Check([(25, Metadata("Pay 100", "2026-12-06", dateAsElement: false, dictionary: "/Type /Metadata /Subtype /XML /Metadata 4 0 R")), .. Signature], basis: basis));
    }

    [Fact]
    public void The_number_of_document_time_stamps_is_bounded()
    {
        var (pdf, range) = LongTermFile(LongTerm, Stamp(15), StoreAgain, Stamp(21, "6 0 R 8 0 R 15 0 R", " /DSS 19 0 R"));
        using var one = new PdfInspection(PdfLimits.Default with { MaxDocumentTimeStamps = 1 });
        Assert.Equal((PdfCheck.TooComplex, PdfPart.TimeStamp), Verdict(one.Check(pdf, Basis.Length, range)));

        using var two = new PdfInspection(PdfLimits.Default with { MaxDocumentTimeStamps = 2 });
        Assert.Equal((PdfCheck.Accepted, PdfPart.ValidationData), Verdict(two.Check(pdf, Basis.Length, range)));
    }

    [Fact]
    public void A_server_busy_with_other_pdfs_says_so()
    {
        var (pdf, range) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer));
        var gate = new SemaphoreSlim(1, 1);
        using var inspection = new PdfInspection(PdfLimits.Default with { QueueWait = TimeSpan.Zero }, gate);

        // Another check holds the only place.
        gate.Wait(TestContext.Current.CancellationToken);
        Assert.Equal((PdfCheck.Busy, PdfPart.Signature), Verdict(inspection.Check(pdf, Basis.Length, range)));

        gate.Release();
        Assert.Equal((PdfCheck.Accepted, PdfPart.Signature), Verdict(inspection.Check(pdf, Basis.Length, range)));
    }

    /// <summary>
    /// The signed version with objects replaced or added, and another object first in the file.
    /// </summary>
    /// <param name="objects">The objects that replace those of the same number or are added after them.</param>
    /// <param name="first">An object written before all others (the first object of the file), or null.</param>
    /// <returns>The file as text.</returns>
    private static string BasisOf((int Number, string Body)[] objects, (int Number, string Body)? first = null)
    {
        (int Number, string Body)[] standard =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>"),
            (4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
            (5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (6, "<< /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>"),
            (7, "<< /Producer (Word) /ModDate (D:20261201) >>"),
        ];
        (int Number, string Body)[] head = first is { } object1 ? [object1] : [];
        return PdfFixture.Write(
            Trailer,
            [
                .. head,
                .. standard.Select(o => objects.Any(x => x.Number == o.Number) ? objects.First(x => x.Number == o.Number) : o),
                .. objects.Where(x => standard.All(o => o.Number != x.Number)),
            ]);
    }

    /// <summary>
    /// Signs the signed version with objects of its own in the signature's update, appends an update after the signed
    /// bytes and checks it as validation data: the signature's update is read as the version the update follows.
    /// </summary>
    /// <param name="signed">The objects the signature's update adds besides the signer's.</param>
    /// <param name="then">The objects of the update after the signed bytes.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck AfterSigning((int Number, string Body)[] signed, (int Number, string Body)[] then)
    {
        var (bytes, _) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, [.. signed, .. Signer]));
        var pdf = Encoding.Latin1.GetBytes(PdfFixture.Append(Encoding.Latin1.GetString(bytes), Trailer, then));
        return PdfIncrement.CheckValidationData(pdf, bytes.Length);
    }

    /// <summary>
    /// The signed version, with parts replaced.
    /// </summary>
    /// <param name="resources">The page's resources.</param>
    /// <param name="field">The text field.</param>
    /// <param name="font">The font.</param>
    /// <returns>The file as text.</returns>
    private static string BasisWith(
        string resources = "/Font << /F1 5 0 R >>",
        string field = "<< /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>",
        string font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
        => PdfFixture.Write(
            Trailer,
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << {resources} >> /Annots [6 0 R] >>"),
            (4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
            (5, font),
            (6, field),
            (7, "<< /Producer (Word) /ModDate (D:20261201) >>"));

    /// <summary>
    /// The signed version followed by cross-reference streams of one-byte rows (<c>/W [1 0 0]</c>: free entries), each
    /// a revision of its own, compressed to a few kilobytes.
    /// </summary>
    /// <param name="sections">How many streams.</param>
    /// <param name="count">How many numbers each lists.</param>
    /// <param name="sameNumbers">Whether every stream lists the same numbers (else each its own).</param>
    /// <returns>The file as text.</returns>
    private static string XrefStreams(int sections, int count, bool sameNumbers)
    {
        var text = new StringBuilder(Basis);
        var rows = PdfFixture.Flate(new byte[count]);
        for (var i = 0; i < sections; i++)
        {
            var first = 100 + (sameNumbers ? 0 : i * count);
            var at = text.Length;
            var dictionary = string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /W [1 0 0] /Index [{first} {count}] /Size {first + count} /Prev {PdfFixture.StartXref(text.ToString())} /Root 1 0 R /Info 7 0 R /Filter /FlateDecode");
            text.Append(CultureInfo.InvariantCulture, $"{30 + i} 0 obj\n").Append(PdfFixture.Stream(dictionary, rows)).Append(CultureInfo.InvariantCulture, $"\nendobj\nstartxref\n{at}\n%%EOF\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// An XMP metadata stream with a title and a modification date, the date as an attribute or as an element.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="date">The modification and metadata date.</param>
    /// <param name="dateAsElement">Whether the modification date is an element rather than an attribute.</param>
    /// <param name="inDate">What the modification date element holds after the date.</param>
    /// <param name="history">The history of the document (<c>xmpMM:History</c>), after the metadata date.</param>
    /// <param name="dictionary">The stream's dictionary besides its length.</param>
    /// <param name="titleAttributes">Attributes of the title's element.</param>
    /// <param name="liAttributes">Attributes of the title's item besides its language.</param>
    /// <returns>The stream object's body.</returns>
    private static string Metadata(string title, string date, bool dateAsElement, string inDate = "", string history = "", string dictionary = "/Type /Metadata /Subtype /XML", string titleAttributes = "", string liAttributes = "")
    {
        var modified = dateAsElement ? string.Empty : $" xmp:ModifyDate=\"{date}\"";
        var element = dateAsElement ? $"<xmp:ModifyDate>{date}{inDate}</xmp:ModifyDate>" : string.Empty;
        var xml = "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\">"
            + "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + $"<rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"{modified}>"
            + $"<dc:title{titleAttributes}><rdf:Alt><rdf:li xml:lang=\"x-default\"{liAttributes}>{title}</rdf:li></rdf:Alt></dc:title>{element}"
            + $"<xmp:MetadataDate>{date}</xmp:MetadataDate>{history}</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";
        return PdfFixture.Stream(dictionary, Encoding.UTF8.GetBytes(xml));
    }

    /// <summary>
    /// The update of a document time-stamp as the IIT library writes it: the catalog and the page with its invisible
    /// field and widget, the time-stamp dictionary.
    /// </summary>
    /// <param name="number">The number of the field (the dictionary takes the next one).</param>
    /// <param name="fields">The fields (and the page's annotations) before it.</param>
    /// <param name="dss">The catalog's store.</param>
    /// <returns>The objects.</returns>
    private static (int Number, string Body)[] Stamp(int number, string fields = "6 0 R 8 0 R", string dss = " /DSS 11 0 R") =>
    [
        (1, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{fields} {number} 0 R] /SigFlags 3 >>{dss} >>")),
        (3, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [{fields} {number} 0 R] >>")),
        (number, string.Create(CultureInfo.InvariantCulture, $"<< /FT /Sig /T (Timestamp{number}) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /F 132 /V {number + 1} 0 R /P 3 0 R >>")),
        (number + 1, $"<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 {PdfFixture.ByteRange} /Contents <{new string('0', 64)}> >>"),
    ];

    /// <summary>
    /// The signed version followed by updates, each signed in turn when it holds a signature dictionary to fill in.
    /// </summary>
    /// <param name="updates">The updates.</param>
    /// <returns>The file and the range of the signature (of the signed version, not of the updates).</returns>
    private static (byte[] Pdf, PdfByteRange Range) LongTermFile(params (int Number, string Body)[][] updates)
    {
        var (signed, range) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer));
        var text = Encoding.Latin1.GetString(signed);
        foreach (var update in updates)
        {
            text = Encoding.Latin1.GetString(PdfFixture.Sign(PdfFixture.Append(text, Trailer, update)).Pdf);
        }

        return (Encoding.Latin1.GetBytes(text), range);
    }

    /// <summary>
    /// Checks a signed file as the server does.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The new signature's range.</param>
    /// <returns>The verdict, its part and the document time-stamps.</returns>
    private static (PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfByteRange> Stamps) Inspect(byte[] pdf, PdfByteRange range)
    {
        using var inspection = new PdfInspection(PdfLimits.Default);
        return inspection.Check(pdf, Basis.Length, range);
    }

    /// <summary>
    /// The verdict and its part of a check.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <returns>The verdict and its part.</returns>
    private static (PdfCheck Verdict, PdfPart Part) Verdict((PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfByteRange> Stamps) check) => (check.Verdict, check.Part);

    /// <summary>
    /// The signed version with more pages (objects 100 on) and an array (object 10), each page holding a literal
    /// string: nested, each page is written inside the string of the one before and the last one holds the content,
    /// so every page's string holds all that follows it (review R3-V01); apart, each holds the content.
    /// </summary>
    /// <param name="count">How many pages.</param>
    /// <param name="content">How many bytes the content has.</param>
    /// <param name="nested">Whether the pages are written inside one another.</param>
    /// <returns>The file as text.</returns>
    private static string OverlappingPages(int count, int content, bool nested = true)
    {
        static string Page(int number) => string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (");
        var numbers = Enumerable.Range(100, count).ToArray();
        var kids = string.Join(' ', numbers.Select(static n => string.Create(CultureInfo.InvariantCulture, $"{n} 0 R")));
        var filler = new string('x', content);
        (int Number, string Body)[] pages;
        if (nested)
        {
            // The first page's body holds the others: each begins a line inside the string of the one before.
            var body = new StringBuilder("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (");
            foreach (var number in numbers.Skip(1))
            {
                body.Append('\n').Append(Page(number));
            }

            body.Append(filler);
            for (var i = 1; i < count; i++)
            {
                body.Append(") >>\nendobj\n");
            }

            pages = [(numbers[0], body.Append(") >>").ToString())];
        }
        else
        {
            pages = [.. numbers.Select(n => (n, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X ({filler}) >>"))];
        }

        var text = PdfFixture.Write(
            Trailer,
            [
                (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>"),
                (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [3 0 R {kids}] /Count {count + 1} >>")),
                (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>"),
                (4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
                (5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
                (6, "<< /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>"),
                (7, "<< /Producer (Word) /ModDate (D:20261201) >>"),
                (10, "[1 2 3]"),
                .. pages,
            ]);

        // The table lists the pages written inside the first one where they begin.
        var entries = string.Concat(numbers.Skip(nested ? 1 : count).Select(n => Entry(n, PdfFixture.OffsetOf(text, n))));
        var trailer = text.LastIndexOf("trailer\n", StringComparison.Ordinal);
        return string.Concat(text.AsSpan(0, trailer), entries, text.AsSpan(trailer));
    }

    /// <summary>
    /// Appends validation data whose one new object, a certificate's data, holds a whole revision that changes the
    /// page's content to "Pay 900": its definition, a table listing it and a trailer whose <c>/Prev</c> is the file's
    /// last table. No viewer reaches it unless a <c>startxref</c> names it (review R6-V01).
    /// </summary>
    /// <param name="pdf">The file so far.</param>
    /// <returns>The file as text and where the hidden revision's table stands.</returns>
    private static (string Pdf, int Xref) HiddenRevision(string pdf)
    {
        const string Header = "21 0 obj\n";
        var data = new StringBuilder("4 0 obj\n<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 900) Tj ET\nendstream\nendobj\nxref\n4 1\n{0:D10} 00000 n \n")
            .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 22 /Prev {PdfFixture.StartXref(pdf)} /Root 1 0 R /Info 7 0 R >>\n")
            .ToString();
        var length = data.Length - "{0:D10}".Length + 10;
        var start = pdf.Length + Header.Length + string.Create(CultureInfo.InvariantCulture, $"<< /Length {length} >> stream\n").Length;
        data = string.Format(CultureInfo.InvariantCulture, data, start);
        var text = PdfFixture.Append(pdf, Trailer, [(21, string.Create(CultureInfo.InvariantCulture, $"<< /Length {data.Length} >> stream\n{data}\nendstream"))]);
        return (text, start + data.IndexOf("xref\n", StringComparison.Ordinal));
    }

    /// <summary>
    /// The signature with its widget written another way.
    /// </summary>
    /// <param name="entries">The widget's rectangle, flags and appearance.</param>
    /// <returns>The objects.</returns>
    private static (int Number, string Body)[] Widget(string entries)
        => [(8, $"<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget {entries} /V 9 0 R /P 3 0 R >>"), Signature[1]];

    /// <summary>
    /// Appends an update to the signed version, fills in its signature's range and checks it.
    /// </summary>
    /// <param name="objects">The objects of the update.</param>
    /// <param name="trailer">The trailer of the update.</param>
    /// <param name="basis">The signed version.</param>
    /// <param name="entries">Extra subsections of the update's table.</param>
    /// <param name="signed">Whether the update holds the signature whose range is checked.</param>
    /// <param name="limits">The limits of the check.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck Check((int Number, string Body)[] objects, string trailer = Trailer, string? basis = null, string entries = "", bool signed = true, PdfLimits? limits = null)
    {
        basis ??= Basis;
        var (pdf, range) = PdfFixture.Sign(PdfFixture.Append(basis, trailer, objects, entries));
        return PdfIncrement.CheckUpdate(pdf, basis.Length, pdf.Length, signed ? range : null, new PdfBudget(limits ?? PdfLimits.Default));
    }

    /// <summary>
    /// Checks a file written by hand.
    /// </summary>
    /// <param name="pdf">The file as text.</param>
    /// <param name="basisLength">The length of the signed version.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck Read(string pdf, int basisLength) => PdfIncrement.CheckUpdate(Encoding.Latin1.GetBytes(pdf), basisLength);

    /// <summary>
    /// Checks the signature with an extra object that the update's cross-reference leaves out.
    /// </summary>
    /// <param name="number">The object's number.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck Unlisted(int number)
    {
        var text = PdfFixture.Append(Basis, Trailer, [(number, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), .. Signature]);
        var entry = Entry(number, PdfFixture.OffsetOf(text, number));
        return Read(text.Replace(entry, string.Empty, StringComparison.Ordinal), Basis.Length);
    }

    /// <summary>
    /// A subsection of a table with one entry in use.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="offset">Its offset.</param>
    /// <returns>The subsection.</returns>
    private static string Entry(int number, int offset) => string.Create(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");

    /// <summary>
    /// The signed version as the IIT library writes it: the basis and the update with the signature.
    /// </summary>
    /// <returns>The file as text.</returns>
    private static string Signed() => Encoding.Latin1.GetString(PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer)).Pdf);

    /// <summary>
    /// Appends validation data to the signed version.
    /// </summary>
    /// <param name="objects">The objects of the validation data.</param>
    /// <returns>The file, the length of its signed bytes and the signature's range.</returns>
    private static (byte[] Pdf, int SignedLength, PdfByteRange Range) Validated((int Number, string Body)[] objects)
    {
        var (signed, range) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer));
        var text = PdfFixture.Append(Encoding.Latin1.GetString(signed), Trailer, objects);
        return (Encoding.Latin1.GetBytes(text), signed.Length, range);
    }

    /// <summary>
    /// Appends an update whose page sits in a compressed object stream listed by a cross-reference stream with a PNG
    /// predictor, as newer writers produce it.
    /// </summary>
    /// <param name="page">The page's new definition.</param>
    /// <param name="listed">Whether the cross-reference lists the page.</param>
    /// <returns>The file as text.</returns>
    private static string Compressed(string page, bool listed = true)
    {
        var text = new StringBuilder(Basis);
        var offsets = new Dictionary<int, int>();
        foreach (var (number, body) in Signature)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        offsets[20] = text.Length;
        text.Append("20 0 obj\n").Append(PdfFixture.Stream("/Type /ObjStm /N 1 /First 4 /Filter /FlateDecode", PdfFixture.Flate(Encoding.Latin1.GetBytes("3 0 " + page)))).Append("\nendobj\n");

        // Rows of W [1 4 2]: object 3 in stream 20, then 8, 9, 20 and the cross-reference stream 21 itself.
        offsets[21] = text.Length;
        var rows = new List<byte[]>();
        if (listed)
        {
            rows.Add(Row(2, 20, 0));
        }

        rows.AddRange(((int[])[8, 9, 20, 21]).Select(n => Row(1, offsets[n], 0)));
        var predicted = new List<byte>();
        for (var r = 0; r < rows.Count; r++)
        {
            predicted.Add(2);
            predicted.AddRange(rows[r].Select((b, c) => (byte)(b - (r > 0 ? rows[r - 1][c] : 0))));
        }

        var index = listed ? "3 1 8 2 20 2" : "8 2 20 2";
        text.Append("21 0 obj\n")
            .Append(PdfFixture.Stream(string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 22 /Prev {PdfFixture.StartXref(Basis)} /Root 1 0 R /Info 7 0 R /W [1 4 2] /Index [{index}] /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 7 >>"), PdfFixture.Flate([.. predicted])))
            .Append(CultureInfo.InvariantCulture, $"\nendobj\nstartxref\n{offsets[21]}\n%%EOF\n");
        return Encoding.Latin1.GetString(PdfFixture.Sign(text.ToString()).Pdf);

        static byte[] Row(byte kind, int second, int third) =>
            [kind, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third];
    }
}
