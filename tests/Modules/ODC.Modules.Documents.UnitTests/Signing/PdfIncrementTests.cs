using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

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

    /// <summary>
    /// The validation data of a B-LT signature: the catalog with its store, the store and its data, the document
    /// information with a new date.
    /// </summary>
    private static readonly (int Number, string Body)[] LongTerm =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>"),
        (11, "<< /Type /DSS /Certs [12 0 R] /OCSPs [13 0 R] >>"),
        (12, "<< /Length 4 >> stream\nCERT\nendstream"),
        (13, "<< /Length 4 >> stream\nOCSP\nendstream"),
        (7, "<< /Producer (IIT) /ModDate (D:20261207) >>"),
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

    /// <summary>
    /// The signer's update of <see cref="FormBasis"/>: the form, the page with its widget (still drawing through the
    /// dictionary 16), the information and the signature.
    /// </summary>
    private static readonly (int Number, string Body)[] FormSigner =
    [
        (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> >>"),
        (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> /XObject 16 0 R >> /Annots [6 0 R 8 0 R] >>"),
        (7, "<< /Producer (IIT) /ModDate (D:20261206) >>"),
        .. Signature,
    ];

    /// <summary>
    /// The reviewer's validation data (review R3-X01): the store, and the dictionary 16 defined again to name a new form
    /// 17 that paints over the page and says "Pay 900".
    /// </summary>
    private static readonly (int Number, string Body)[] FormAttack = [.. LongTerm, (16, "<< /Fm 17 0 R >>"), FormPay900(17)];

    [Fact]
    public void The_information_a_signer_names_and_never_writes_is_accepted_only_where_there_was_none()
    {
        // The IIT library signing a document without information (found with a real key on 2027-01-02): its trailer
        // names as /Info the number the document's /Size gave, which nobody writes, then the same number under
        // generation 1 with the validation data; the information itself stands under a number nothing refers to.
        const string Named = "/Root 1 0 R /Info 7 0 R";
        const string NamedAgain = "/Root 1 0 R /Info 7 1 R";
        var bare = PdfFixture.Write(
            "/Root 1 0 R",
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> /Annots [6 0 R] >>"),
            (4, "<< /Length 29 >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
            (5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (6, "<< /FT /Tx /T (Amount) /V (100) /Type /Annot /Subtype /Widget /Rect [10 10 90 30] /P 3 0 R >>"));
        (int Number, string Body)[] signer = [.. Signature, (10, "<< /Producer () /CreationDate (D:20261206) >>")];
        Assert.Equal(PdfCheck.Accepted, Check(signer, trailer: Named, basis: bare));
        Assert.Equal(PdfCheck.Accepted, Check(signer, trailer: NamedAgain, basis: bare));

        // Never in place of information the signed version has: it would be lost.
        Assert.Equal(PdfCheck.Changed, Check(Signature, trailer: "/Root 1 0 R /Info 30 0 R"));
        Assert.Equal(PdfCheck.Changed, Check(Signature, trailer: "/Root 1 0 R /Info 30 1 R"));

        // The validation data under such a trailer, and the number staying unwritten: whoever defines it later defines
        // an object the signed file already refers to.
        var signed = Encoding.Latin1.GetString(PdfFixture.Sign(PdfFixture.Append(bare, Named, signer)).Pdf);
        (int Number, string Body)[] store =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /DSS 11 0 R >>"),
            (11, "<< /Type /DSS /Certs [12 0 R] >>"),
            (12, "<< /Length 4 >> stream\nCERT\nendstream"),
        ];
        PdfCheck After(string trailer, params (int Number, string Body)[] more)
            => PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(PdfFixture.Append(signed, trailer, [.. store, .. more])), signed.Length);
        Assert.Equal(PdfCheck.Accepted, After(Named));
        Assert.Equal(PdfCheck.Accepted, After(NamedAgain, (13, "<< /Producer () /CreationDate (D:20261206) >>")));
        Assert.Equal(PdfCheck.Changed, After(Named, (7, "<< /Producer (IIT) >>")));
        Assert.Equal(PdfCheck.Changed, After(Named, (7, "<< /Producer (IIT) /Title (Pay 900) >>")));
    }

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
        var (verdict, _, stamps, _) = Inspect(pdf, range);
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
        static (int, string) Packed(int container, int number) => (container, PdfFixture.Stream(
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

        // The control on the same deadline (review R7-V05): the clock is looked at only after a share of work (16 KB
        // scanned), so the same update without its comment is read whole on a deadline that has passed, while the
        // comment's bytes alone bring the reading to the clock. (The signed version is read on a budget of its own.)
        static PdfUpdate ReadOnTheDeadline((int Number, string Body)[] objects)
        {
            var pdf = Encoding.Latin1.GetBytes(PdfFixture.Append(Basis, Trailer, objects));
            var before = PdfFile.Read(pdf, Basis.Length, new PdfBudget(PdfLimits.Default));
            return PdfUpdate.Read(pdf, Basis.Length, pdf.Length, before, new PdfBudget(PdfLimits.Default with { Deadline = TimeSpan.Zero }));
        }

        Assert.Equal(3, ReadOnTheDeadline([(11, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), .. Signature]).Objects.Count());
        Assert.True(Assert.Throws<PdfStructureException>(() => ReadOnTheDeadline(commented)).TooComplex);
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

        // Without the comment only a viewer that rebuilds the cross-reference from the text of the file reaches the
        // hidden revision: the update may not hide it either (the defence in depth of reviews R6-A01 and R6-A02).
        Assert.Equal((PdfCheck.Malformed, PdfPart.ValidationData), Verdict(Inspect(Encoding.Latin1.GetBytes(hidden), range)));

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
    public void The_reviewers_stream_whose_length_names_itself_is_refused()
    {
        // Review R3-W01 as the reviewer wrote it, a PDF of a few hundred bytes: 5 0 obj << /Length 5 0 R >> ended the
        // process when the check read the object, here when the signature's update defines it again.
        var basis = BasisOf([(5, "<< /Length 5 0 R >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream")]);
        Assert.Equal(PdfCheck.Malformed, Check([(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"), .. Signature], basis: basis));
        Assert.Equal(PdfCheck.Malformed, Check([(5, "<< /Length 5 0 R >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"), .. Signature]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_number_the_signed_version_freed_is_compared_with_its_last_definition(int generation)
    {
        // The reviewer's file (review R3-X01): the signed page draws through the dictionary 16, whose form 15 says
        // "Pay 100"; a section after it says 16 is free; validation data define 16 again, now naming the form 17 that
        // paints "Pay 100" over and says "Pay 900". The check took 16 for free and its definition for a new object; PDFium
        // frees nothing for a classic table's free row, whatever its generation (review R6-Z05), so for it 16 was never
        // freed and the new definition replaced the one the page shows. Without the free entry the definition is compared with the signed one and refused (the control).
        var basis = FormBasis();
        var (plain, plainLength) = SignedThen(basis, LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(plain, plainLength));
        var (control, controlLength) = SignedThen(basis, FormAttack);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(control, controlLength));

        // With the free entry, of either generation, 16 keeps its last definition: defined again after the signed
        // version it is a change of that object, refused like the control. A document whose history frees objects (as
        // incremental saves do) is still signed, and its validation data accepted.
        var freed = PdfFixture.Append(basis, Trailer, [], entries: Free(16, generation));
        var (pdf, signedLength) = SignedThen(freed, FormAttack);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(pdf, signedLength));
        (pdf, signedLength) = SignedThen(freed, LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));
        var (signed, range) = PdfFixture.Sign(PdfFixture.Append(freed, Trailer, FormSigner));
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckUpdate(signed, freed.Length, range));

        // The signature's update defining it again is compared too; one listing it at its old place brings back for
        // pdf.js what it took as free, and is refused like any entry to an older definition.
        (signed, range) = PdfFixture.Sign(PdfFixture.Append(freed, Trailer, [.. FormSigner, (16, "<< /Fm 17 0 R >>"), FormPay900(17)]));
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckUpdate(signed, freed.Length, range));
        Assert.Equal(PdfCheck.Malformed, Check(FormSigner, basis: freed, entries: Entry(16, PdfFixture.OffsetOf(basis, 16))));

        // A free entry after the signed version stays refused: in the signature's update, or in validation data before
        // 16 is defined again.
        Assert.Equal(PdfCheck.Malformed, Check(FormSigner, basis: basis, entries: Free(16, generation)));
        var (signedOnly, _) = PdfFixture.Sign(PdfFixture.Append(basis, Trailer, FormSigner));
        var text = PdfFixture.Append(Encoding.Latin1.GetString(signedOnly), Trailer, LongTerm, entries: Free(16, generation));
        text = PdfFixture.Append(text, Trailer, [.. FormAttack.Where(static o => o.Number is 16 or 17)]);
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(text), signedOnly.Length));
    }

    [Fact]
    public void A_number_keeps_its_generation_after_the_signed_version()
    {
        // A number freed and used again under the next generation, as Acrobat saves it (the page names the new generation),
        // is signed as usual. A page still naming the old one is a broken cross-reference for pdf.js (review R6-Z01).
        var basis = FormBasis();
        var page = FormSigner.Single(static o => o.Number == 3).Body.Replace(" 8 0 R]", "]", StringComparison.Ordinal);
        string Reused(string body) => Regenerated(
            PdfFixture.Append(PdfFixture.Append(basis, Trailer, [], entries: Free(16, 1)), Trailer, [(3, body), (16, "<< /Fm 15 0 R >>")]), 16);
        var reused = Reused(page.Replace("/XObject 16 0 R", "/XObject 16 1 R", StringComparison.Ordinal));
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: reused));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Reused(page)));

        // An update defining a number in use again under another generation (review R3-X01): a reader that checks a
        // reference's generation and one that does not would take different objects.
        Assert.Equal(PdfCheck.Malformed, Check([(16, "<< /Fm 15 0 R >>"), .. Signature], basis: reused));
        var (pdf, range) = PdfFixture.Sign(Regenerated(PdfFixture.Append(basis, Trailer, [(16, "<< /Fm 15 0 R >>"), .. FormSigner]), 16));
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckUpdate(pdf, basis.Length, range));
        Assert.Equal(PdfCheck.Accepted, Check(FormSigner, basis: basis));
    }

    [Fact]
    public void A_hybrid_files_stream_decides_what_its_table_frees()
    {
        // A table and its /XRefStm are one revision (review R3-X01). A number free in the table and in use in the stream
        // is in use, as PDFium reads it; in use in both at two places, or in use in the table and free in the stream, it
        // is read differently by different viewers.
        var basis = FormBasis();
        var original = PdfFixture.OffsetOf(basis, 16);

        // pdf.js keeps the table's row: for it 16, which the page draws through, is free (review R6-A02). A number nothing
        // refers to is drawn by no viewer.
        var unused = BasisOf([(16, "<< /Fm 5 0 R >>"), (15, "<< /Unused true >>")]);
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Hybrid(basis, table: null, stream: true)));
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: Hybrid(unused, table: null, stream: true)));
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: Hybrid(basis, table: -1, stream: true)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Hybrid(basis, table: original, stream: true)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Hybrid(basis, table: -1, stream: false)));

        // What the stream decides is the object an update is compared with.
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(Hybrid(unused, table: null, stream: true), Trailer, Signer));
        var text = PdfFixture.Append(Encoding.Latin1.GetString(signed), Trailer, [.. LongTerm, (16, "<< /Fm 17 0 R >>")]);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(text), signed.Length));

        // A cross-reference stream that frees 16 after the section that uses it: signed as usual, and 16 is compared
        // with its last definition afterwards.
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: FreedByStream(basis)));
        var (pdf, signedLength) = SignedThen(FreedByStream(basis), FormAttack);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(pdf, signedLength));
        (pdf, signedLength) = SignedThen(FreedByStream(basis), LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));
    }

    [Fact]
    public void Validation_data_may_add_only_what_the_document_security_store_reaches()
    {
        // A form a page could draw, which nothing of the store reaches (review R3-X01): refused, though nothing refers to
        // it yet.
        Assert.Equal(PdfCheck.Changed, ValidationData([.. LongTerm, FormPay900(15)]));

        // A copy of the document information nothing refers to, as the IIT library writes beside its store: accepted;
        // with any other entry, as a stream, or referred to by the signed version, refused.
        Assert.Equal(PdfCheck.Accepted, ValidationData([.. LongTerm, (15, "<< /CreationDate (D:20261213120000+02'00') /Producer (IIT) >>")]));
        Assert.Equal(PdfCheck.Changed, ValidationData([.. LongTerm, (15, "<< /CreationDate (D:20261213120000+02'00') /Resources 4 0 R >>")]));
        Assert.Equal(PdfCheck.Changed, ValidationData([.. LongTerm, (15, "<< /Producer (IIT) /Length 4 >> stream\nq Q\nendstream")]));

        // Reached through the store: its certificates, answers, lists and /VRI entries; a store written in the catalog.
        Assert.Equal(PdfCheck.Accepted, ValidationData(
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>"),
            (11, "<< /Type /DSS /Certs [12 0 R] /OCSPs [13 0 R] /CRLs [14 0 R] /VRI << /ABCDEF 15 0 R >> >>"),
            (12, "<< /Length 4 >> stream\nCERT\nendstream"),
            (13, "<< /Length 4 >> stream\nOCSP\nendstream"),
            (14, "<< /Length 3 >> stream\nCRL\nendstream"),
            (15, "<< /Cert [12 0 R] /OCSP [13 0 R] /TU (D:20261207) >>"),
        ]));
        Assert.Equal(PdfCheck.Accepted, ValidationData(
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS << /Certs [12 0 R] >> >>"),
            (12, "<< /Length 4 >> stream\nCERT\nendstream"),
        ]));

        // An object the store reaches that the signed version already refers to.
        var dangling = BasisWith(resources: "/Font << /F1 5 0 R /F2 15 0 R >>");
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(dangling, Trailer, Signature));
        PdfCheck Stored(int number)
        {
            var text = PdfFixture.Append(
                Encoding.Latin1.GetString(signed),
                Trailer,
                [
                    (1, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /DSS << /Certs [{number} 0 R] >> >>")),
                    (number, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"),
                ]);
            return PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(text), signed.Length);
        }

        Assert.Equal(PdfCheck.Accepted, Stored(16));
        Assert.Equal(PdfCheck.Changed, Stored(15));

        // Written with a cross-reference stream and an object stream: the update's own streams come with it.
        (int, string)[] store =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>"),
            (11, "<< /Type /DSS /Certs [12 0 R] /VRI << /ABCDEF 13 0 R >> >>"),
            (12, "<< /Length 4 >> stream\nCERT\nendstream"),
        ];
        var compressed = Encoding.Latin1.GetBytes(StreamRevision(Signed(), store, [(13, "<< /Cert [12 0 R] >>")], container: 30));
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(compressed, Signed().Length));
        var hidden = Encoding.Latin1.GetBytes(StreamRevision(Signed(), store, [(13, "<< /Cert [12 0 R] >>"), (14, "<< /Fm 4 0 R >>")], container: 30));
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(hidden, Signed().Length));
    }

    [Fact]
    public void A_copy_of_the_information_is_taken_only_while_nothing_refers_to_it()
    {
        // Review R7-Y05: the copy the IIT library writes beside its store is accepted only while nothing refers to it — a
        // viewer that follows a reference to it would read it as whatever the reference makes of it.
        (int Number, string Body) copy = (15, "<< /Producer (IIT) /Creator (IIT) /CreationDate (D:20261213120000+02'00') /ModDate (D:20261213120000+02'00') >>");
        Assert.Equal(PdfCheck.Accepted, ValidationData([.. LongTerm, copy]));

        // Named by a trailer of the update under any key but /Info (where it is the new document information).
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(Basis, Trailer, Signer));
        PdfCheck Trailed(string trailer) => PdfIncrement.CheckValidationData(
            Encoding.Latin1.GetBytes(PdfFixture.Append(Encoding.Latin1.GetString(signed), trailer, [.. LongTerm, copy])),
            signed.Length);
        Assert.Equal(PdfCheck.Changed, Trailed(Trailer + " /Copy 15 0 R"));
        Assert.Equal(PdfCheck.Accepted, Trailed("/Root 1 0 R /Info 15 0 R"));

        // Named by another new object of the update (which the store does not reach either); named by the store, it is a
        // part of the store.
        Assert.Equal(PdfCheck.Changed, ValidationData([.. LongTerm, copy, (14, "<< /Copy 15 0 R >>")]));
        Assert.Equal(PdfCheck.Accepted, ValidationData(
        [
            (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 11 0 R >>"),
            (11, "<< /Type /DSS /Certs [12 0 R] /Extra 15 0 R >>"),
            (12, "<< /Length 4 >> stream\nCERT\nendstream"),
            copy,
        ]));

        // Named by the signed version: by an object in use, or by the last definition of a number its history freed
        // (review R6-Y01: a viewer that skips the free row still follows that reference).
        // (Signed without rewriting the page, so the page in use keeps its reference to 15.)
        var (dangling, _) = PdfFixture.Sign(PdfFixture.Append(BasisWith(resources: "/Font << /F1 5 0 R /F2 15 0 R >>"), Trailer, Signature));
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(
            Encoding.Latin1.GetBytes(PdfFixture.Append(Encoding.Latin1.GetString(dangling), Trailer, [.. LongTerm, copy])),
            dangling.Length));
        foreach (var generation in (int[])[0, 1])
        {
            var named = PdfFixture.Append(FormBasis("<< /Fm 15 0 R /Copy 18 0 R >>"), Trailer, [], entries: Free(16, generation));
            var (pdf, signedLength) = SignedThen(named, [.. LongTerm, (18, copy.Body)]);
            Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(pdf, signedLength));
            (pdf, signedLength) = SignedThen(PdfFixture.Append(FormBasis(), Trailer, [], entries: Free(16, generation)), [.. LongTerm, (18, copy.Body)]);
            Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));
        }
    }

    [Fact]
    public void A_freed_number_is_defined_again_only_under_the_generation_of_its_last_definition()
    {
        // Review R6-Y02: the update defines the number the signed version freed again, a change of the object a viewer
        // that skips the free row still reads. Under the generation of its last definition it is compared with it (and
        // refused here as any change of validation data); under another one pdf.js, following the page's reference of
        // generation 0, would find an object of generation 1, rebuild the cross-reference from the text and read other
        // objects than the check: unreadable.
        var freed = PdfFixture.Append(FormBasis(), Trailer, [], entries: Free(16, 0));
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(freed, Trailer, FormSigner));
        var again = PdfFixture.Append(Encoding.Latin1.GetString(signed), Trailer, [.. LongTerm, (16, "<< /Fm 15 0 R >>")]);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(again), signed.Length));
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(Regenerated(again, 16)), signed.Length));

        // The catalog the trailer names as 1 0 R written again as 1 1 obj (the reviewer's file): pdf.js would rebuild the
        // cross-reference; generation 0 is the control.
        var (pdf, signedLength, _) = Validated(LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));
        var catalog = Regenerated(Encoding.Latin1.GetString(pdf), 1);
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(catalog), signedLength));
    }

    [Fact]
    public void An_object_stream_has_generation_0()
    {
        // Review R6-Z01: validation data whose catalog stands in an object stream. pdf.js asks for the stream under
        // generation 0; finding generation 1, as header and entry agree, it rebuilt the cross-reference from the text of
        // the file, the certificate's bytes included, and showed what both readers never saw. Generation 0 is the control.
        static PdfCheck Stored(bool regenerated)
        {
            var (signed, _) = PdfFixture.Sign(PdfFixture.Append(FormBasis(), Trailer, FormSigner));
            var text = StreamRevision(Encoding.Latin1.GetString(signed), LongTerm[1..], LongTerm[..1], 20);
            return PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(regenerated ? RegeneratedInStream(text, 20) : text), signed.Length);
        }

        Assert.Equal(PdfCheck.Accepted, Stored(regenerated: false));
        Assert.Equal(PdfCheck.Malformed, Stored(regenerated: true));
    }

    [Fact]
    public void An_object_stream_holds_each_number_where_its_entry_says()
    {
        // Review R6-Z01: pdf.js keeps every object of a stream whose entry names the stream, whatever the index, so a
        // number the stream holds twice is another object for it than for a reader that follows the index.
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(FormBasis(), Trailer, FormSigner));
        var text = Encoding.Latin1.GetString(signed);
        PdfCheck Stored((int Number, string Body)[] held) =>
            PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(StreamRevision(text, LongTerm[1..], held, 20)), signed.Length);

        Assert.Equal(PdfCheck.Accepted, Stored(LongTerm[..1]));
        Assert.Equal(PdfCheck.Malformed, Stored([(1, "<< /Type /Catalog >>"), LongTerm[0]]));
    }

    [Fact]
    public void Every_slot_of_an_object_stream_is_read()
    {
        // Review R6-A01: pdf.js reads every slot of an object stream it opens, also one no entry names; one it cannot read
        // makes it rebuild the cross-reference from the text of the file.
        static PdfCheck Holding(string slot, string gap = "") => Check(
            Signature,
            basis: StreamRevision(Basis, [], [(13, "<< /A 1 >>"), (14, slot)], 20, unlisted: 14, gap: gap));

        Assert.Equal(PdfCheck.Accepted, Holding("<< /A 1 >>"));
        Assert.Equal(PdfCheck.Accepted, Holding("null % a comment"));
        foreach (var broken in (string[])["<< /A [", "<< /A 1", "[ 1 2", ")", "(open", "<< >> << >>", "1 2", string.Empty, "% nothing", "endobj"])
        {
            Assert.True(Holding(broken) == PdfCheck.Malformed, $"a slot holding {broken}");
        }

        // What a slot no entry names refers to is no reference of the file: nothing reads it.
        Assert.Equal(PdfCheck.Accepted, Holding("<< /A 40 0 R /B 4 9 R >>"));

        // Only white space stands between the header and the first object: pdf.js reads it with the header.
        Assert.Equal(PdfCheck.Accepted, Holding("<< /A 1 >>", gap: " \n "));
        Assert.Equal(PdfCheck.Malformed, Holding("<< /A 1 >>", gap: ") "));
        Assert.Equal(PdfCheck.Malformed, Holding("<< /A 1 >>", gap: "% a comment\n"));
    }

    [Fact]
    public void A_free_entry_may_not_name_an_object_stream_holding_its_number()
    {
        // Review R6-A01: pdf.js keeps an object of a stream for its number when the entry's next free object is the
        // stream's number and its generation the index, without asking whether the entry is free. 14 stands at index 1.
        var basis = StreamRevision(Basis, [], [(13, "<< /A 1 >>"), (14, "<< /A 1 >>")], 20, unlisted: 14);
        static string Row(int next, int generation) => string.Create(CultureInfo.InvariantCulture, $"14 1\n{next:D10} {generation:D5} f \n");
        PdfCheck Freed(int next, int generation) => Check(Signature, basis: PdfFixture.Append(basis, Trailer, [], entries: Row(next, generation)));
        Assert.Equal(PdfCheck.Malformed, Freed(20, 1));
        Assert.Equal(PdfCheck.Accepted, Freed(20, 0));
        Assert.Equal(PdfCheck.Accepted, Freed(21, 1));

        // In an update, whatever the index; another number is harmless.
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: basis, entries: Row(20, 0)));
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: basis, entries: Row(0, 0)));
    }

    [Theory]
    [InlineData("control")]
    [InlineData("compressed")]
    [InlineData("reserved")] // Quartz (macOS, iOS), Skia (Google Docs)
    [InlineData("extends")] // Adobe PDF Library (Acrobat, PDFMaker, InDesign)
    [InlineData("mupdf")]
    public void A_document_of_a_common_writer_can_be_signed_r6_d02(string writer)
    {
        // Review R6-D02: three forms pdf.js, PDFium and poppler read alike, which the reader refused, and with them most
        // files of Acrobat, macOS, iOS and Google Docs: an object stream that names another in /Extends, the row
        // "0000000000 00000 n" of a number reserved and never written, generation 65536 of object 0.
        var basis = writer switch
        {
            "compressed" => WithObjectStream(string.Empty),
            "extends" => WithObjectStream("/Extends 29 0 R "),
            "reserved" => Reserving(30),
            "mupdf" => Basis.Replace("0000000000 65535 f", "0000000000 65536 f", StringComparison.Ordinal),
            _ => Basis,
        };

        Assert.True(writer == "control" || basis != Basis, "the form is written into the file");
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: basis));
        Assert.Equal(PdfCheck.Accepted, Check(Signer, basis: basis));
    }

    [Fact]
    public void A_reserved_number_is_free_wherever_the_reader_asks_r6_d02()
    {
        // The row "in use at offset 0, generation 0" is a free entry: no viewer reads an object there.
        static PdfFile Sections(string pdf) => PdfFile.Read(Encoding.Latin1.GetBytes(pdf), pdf.Length, new PdfBudget(PdfLimits.Default));
        var reserved = Sections(Reserving(30));
        Assert.False(reserved.InUse(30));
        Assert.False(reserved.EverUsed(30));
        Assert.Null(reserved.LastDefinition(30));

        // Only that very row. Object 0 in use sends pdf.js to rebuild the cross-reference (review R6-Z01); a generation
        // above 0 PDFium would remember and pass over a later definition of the number; a subsection that begins at 1
        // with a free row pdf.js counts from 0, so its rows in use name other numbers for it.
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Basis.Replace("0000000000 65535 f", "0000000000 00000 n", StringComparison.Ordinal)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Reserving(30, "0000000000 00001 n ")));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: PdfFixture.Append(Basis, Trailer, [], entries: "1 2\n0000000000 00001 f \n0000000000 00000 n \n")));

        // Not the number of the file's first object: poppler reads on from offset 0 past the header and takes that
        // object, so the row stays an entry in use, read as it was before.
        var first = BasisOf([], first: (30, "<< /Unused true >>"));
        var taken = first.Replace(Entry(30, PdfFixture.OffsetOf(first, 30)), "30 1\n0000000000 00000 n \n", StringComparison.Ordinal);
        Assert.NotEqual(first, taken);
        Assert.True(Sections(taken).InUse(30));

        // Under it an older definition is kept like under any free row (reviews R3-X01, R6-Z05: PDFium keeps one of a
        // higher generation or in an object stream): the update defining the number again changes that object.
        var basis = FormBasis();
        var over = PdfFixture.Append(basis, Trailer, [], entries: "16 1\n0000000000 00000 n \n");
        var kept = Sections(over);
        Assert.False(kept.InUse(16));
        Assert.True(kept.EverUsed(16));
        Assert.NotNull(kept.LastDefinition(16));
        Assert.Equal(PdfCheck.Accepted, Check(FormSigner, basis: over));
        var (pdf, signedLength) = SignedThen(over, FormAttack);
        Assert.Equal(PdfCheck.Changed, PdfIncrement.CheckValidationData(pdf, signedLength));
        (pdf, signedLength) = SignedThen(over, LongTerm);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(pdf, signedLength));

        // Never in an update: there the row stays an entry in use that names no object, whether the number was ever
        // used (it would end an object PDFium still shows) or not.
        Assert.Equal(PdfCheck.Malformed, Check(FormSigner, basis: basis, entries: "16 1\n0000000000 00000 n \n"));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, entries: "30 1\n0000000000 00000 n \n"));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Reserving(30), entries: "30 1\n0000000000 00000 n \n"));

        // Never in a hybrid file's table: pdf.js and PDFium keep the row over the stream's entry, while a free row
        // would leave the number to the stream (the control: the same file with a true free row).
        var unused = BasisOf([(16, "<< /Fm 5 0 R >>"), (15, "<< /Unused true >>")]);
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: Hybrid(unused, table: null, stream: true)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Hybrid(unused, table: 0, stream: true)));
    }

    [Fact]
    public void Only_the_free_row_of_object_0_carries_generation_65536_r6_d02()
    {
        // MuPDF writes the head of the free list so; nothing refers to object 0, so no viewer reads that generation.
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: Basis.Replace("0000000000 65535 f", "0000000000 65536 f", StringComparison.Ordinal)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Basis.Replace("0000000000 65535 f", "0000000000 65537 f", StringComparison.Ordinal)));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Basis.Replace("0000000000 65535 f", "0000000000 65536 n", StringComparison.Ordinal)));

        // Every other row keeps the limit, free or in use (the control: the same row with 65535).
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: Reserving(30, "0000000000 65535 f ")));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Reserving(30, "0000000000 65536 f ")));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: Reserving(30, "0000000000 65536 n ")));
    }

    [Fact]
    public void An_object_stream_holds_nothing_through_what_it_extends_r6_d02()
    {
        // /Extends is followed by no viewer, so not by the reader either: the number it names counts like any other
        // reference of the file. An update that defines it adds no new object (the control: another number).
        static (int Number, string Body) Font(int number) => (number, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>");
        var extending = WithObjectStream("/Extends 29 0 R ");
        Assert.Equal(PdfCheck.Accepted, Check([Font(28), .. Signature], basis: extending));
        Assert.Equal(PdfCheck.Changed, Check([Font(29), .. Signature], basis: extending));
        Assert.Equal(PdfCheck.Accepted, Check([Font(29), .. Signature], basis: WithObjectStream(string.Empty)));

        // The reference names the generation of its object like every other (review R6-Z01): the stream 30 itself here.
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: WithObjectStream("/Extends 30 0 R ")));
        Assert.Equal(PdfCheck.Malformed, Check(Signature, basis: WithObjectStream("/Extends 30 1 R ")));

        // What stands in the stream it names is held only where an entry says: the rules of every object stream stay
        // (reviews R6-Z01, R6-A01), with the entry or without. 13 is in use in the stream 20; 14 stands there unnamed,
        // and a second stream that extends 20 makes it no object of the file.
        var basis = StreamRevision(Basis, [], [(13, "<< /A 1 >>"), (14, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>")], 20, unlisted: 14);
        var extended = WithObjectStream("/Extends 20 0 R ", basis);
        var file = PdfFile.Read(Encoding.Latin1.GetBytes(extended), extended.Length, new PdfBudget(PdfLimits.Default));
        Assert.True(file.InUse(13));
        Assert.False(file.EverUsed(14));
        Assert.Equal(PdfCheck.Accepted, Check(Signature, basis: extended));
    }

    [Fact]
    public void An_update_never_uses_the_number_of_its_object_stream_again()
    {
        // The objects that stream holds would stand in another object for a viewer that opens it later (review R6-A01).
        var text = StreamRevision(Signed(), LongTerm[1..], LongTerm[..1], 20);
        Assert.Equal(PdfCheck.Accepted, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(text), Signed().Length));
        text = PdfFixture.Append(text, Trailer, [(20, "<< /Producer (IIT) >>")]);
        Assert.Equal(PdfCheck.Malformed, PdfIncrement.CheckValidationData(Encoding.Latin1.GetBytes(text), Signed().Length));
    }

    [Fact]
    public void The_catalog_and_the_page_tree_are_dictionaries_pdf_js_can_read()
    {
        // Review R6-A01: without them pdf.js rebuilds the cross-reference from the text of the file. It reads the token
        // after their endobj with them.
        const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
        static PdfCheck Holding(string body) => Check(Signature, basis: BasisOf([(2, body)]));
        Assert.Equal(PdfCheck.Accepted, Holding(Tree));
        Assert.Equal(PdfCheck.Malformed, Holding("[/Type /Pages]"));
        Assert.Equal(PdfCheck.Malformed, Holding("<< /Type /Pages /Kids [3 0 R] /Count 1 /Length 1 >> stream\nq\nendstream"));

        // The catalog, by the same rule (review R6-B01).
        static PdfCheck Catalog(string body) => Check(Signature, basis: BasisOf([(1, body)]));
        Assert.Equal(PdfCheck.Accepted, Catalog("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>"));
        Assert.Equal(PdfCheck.Malformed, Catalog("[/Type /Catalog /Pages 2 0 R]"));
        Assert.Equal(PdfCheck.Malformed, Catalog("<< /Type /Catalog >>"));
        Assert.Equal(PdfCheck.Malformed, Catalog("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>\nendobj\n)"));

        // The number 0 for pdf.js: a sign or a point before a space, a tab, a line break, "(" or "<" (review R6-B03).
        string[] read =
        [
            "% a comment", "(a string with \\) and (pairs))", new('x', 128), "-1 .5", "- x", "+\tx", ". x", ".", "-(a)", "+<41>", ".<<", "--5", "-.5",
            "-\r\n5", "1.2.x", "5abc", "\u0001" + new string('x', 129), "\u00e9" + new string('x', 129),
        ];
        foreach (var token in read)
        {
            Assert.True(Holding($"{Tree}\nendobj\n{token}") == PdfCheck.Accepted, $"the token {Uri.EscapeDataString(token)}");
        }

        // What makes pdf.js give up: the line breaks after a sign are passed over, those after a point are not, and a
        // NUL or a form feed is no white space there.
        string[] broken =
        [
            ")", "+", "-", "-x", "-\nx", "..5", "-+5", "--- 1", "-\u0000 5", ".\f5", "+/a", "-[", ".)", "->", "-% a comment", new('x', 129),
            "\u0001\u0001" + new string('x', 127),
        ];
        foreach (var token in broken)
        {
            Assert.True(Holding($"{Tree}\nendobj\n{token}") == PdfCheck.Malformed, $"the token {Uri.EscapeDataString(token)}");
        }

        // It reads two tokens after a trailer's dictionary with it.
        static PdfCheck Followed(string tokens) => Check(Signature, basis: Basis.Replace("\nstartxref\n", $"\n{tokens}\nstartxref\n", StringComparison.Ordinal));
        Assert.Equal(PdfCheck.Accepted, Followed("% a comment"));
        Assert.Equal(PdfCheck.Malformed, Followed(")"));
        Assert.Equal(PdfCheck.Malformed, Followed("null )"));
        Assert.Equal(PdfCheck.Accepted, Followed("null null )"));

        // A token ends where pdf.js ends it: the second one of "1.2.x" is the broken ".x".
        Assert.Equal(PdfCheck.Accepted, Followed("- ."));
        Assert.Equal(PdfCheck.Accepted, Followed("1.2 x"));
        Assert.Equal(PdfCheck.Malformed, Followed("1.2.x"));
        Assert.Equal(PdfCheck.Malformed, Followed("- -"));
        Assert.Equal(PdfCheck.Malformed, Followed("\u0001" + new string('x', 129)));
    }

    [Fact]
    public void A_sign_at_the_end_is_a_number_only_at_the_end_of_the_file()
    {
        // For pdf.js "-" before the end of the file is 0 (review R6-B03); a part read that ends before the file does says
        // nothing of the byte after it.
        static void Ahead(string text, int end) =>
            new PdfParser(Encoding.Latin1.GetBytes(text), 0, end, new PdfBudget(PdfLimits.Default)).CheckReadAhead(1);
        foreach (var text in (string[])["-", "+", ".", "-.", "-\n"])
        {
            Ahead(text, text.Length);
            Assert.Throws<PdfStructureException>(() => Ahead(text + "5", text.Length));
        }
    }

    [Fact]
    public void An_update_hides_no_object_and_no_trailer()
    {
        // The defence in depth of reviews R6-A01 and R6-A02: what a viewer that rebuilds the cross-reference from the text
        // of the file would find in the bytes of a certificate, wherever else it stands too.
        static PdfCheck Certificate(string data) => ValidationData(
            [.. LongTerm.Select(o => o.Number == 12 ? (12, PdfFixture.Stream(string.Empty, Encoding.Latin1.GetBytes($"CERT {data} DATA"))) : o)]);
        string[] hidden =
        [
            "4 0 obj", "\r4\t0\n\fobj<<", "x-12\u00a0345 obj(", "endobj", "/endobj", "trailer<</Root 1 0 R>>",
            "trailer \n\u00a0<< ", "xref 0 0 trailer%\n<< >>",

            // Review R3-B01: white space after the word is enough, and a NUL is white space in every one of these.
            "trailer << /Root 1 0 R >>", "trailer \u0000<< /Root 1 0 R >>", "trailer \u0000\u0000<< /Root 1 0 R >>",
            "trailer\u0000<< /Root 1 0 R >>", "trailer\f<<", "trailer\r% a comment\n<< /Root 1 0 R >>", "trailer", "trailer < <",
            "trailer xref", "4\u0000 0 obj", "4 0\u0000obj", "4\u00000\u0000\u0000obj\u0000", "\u00004 0 obj", "endobj\u0000", "\u0000endobj",
        ];
        foreach (var data in hidden)
        {
            Assert.True(Certificate(data) == PdfCheck.Malformed, $"hidden: {Uri.EscapeDataString(data)}");
        }

        string[] harmless =
        [
            "4 0 object", "x4 0 obj", "4 x0 obj", "4 0obj", "40 obj", "endobjx", "xendobj", "trailers", "trailer-", "trailer<x>",
            "trailer/Root", "xref", "xref\u0000", "startxre", "4\u00000obj", "\u0000obj",
        ];
        foreach (var data in harmless)
        {
            Assert.True(Certificate(data) == PdfCheck.Accepted, $"harmless: {Uri.EscapeDataString(data)}");
        }

        // In a string, a comment and a name of the update's objects.
        static PdfCheck Information(string producer) => ValidationData([.. LongTerm[..4], (7, $"<< /Producer {producer} >>")]);
        Assert.Equal(PdfCheck.Accepted, Information("(Word 4 0 object)"));
        Assert.Equal(PdfCheck.Malformed, Information("(Word \r4 0 obj)"));
        Assert.Equal(PdfCheck.Malformed, Information("(Word) % endobj\n"));
        Assert.Equal(PdfCheck.Malformed, Information("(/XRef )"));
        Assert.Equal(PdfCheck.Accepted, Information("(/XRefStm)"));

        // Nearly two megabytes of digits and white space before every "obj" are read in time linear in the update: the
        // check ends within its deadline.
        Assert.Equal(PdfCheck.Accepted, Certificate(string.Concat(Enumerable.Repeat(new string('1', 300_000) + new string(' ', 300_000) + "objx", 3))));
    }

    [Fact]
    public void A_reference_names_the_generation_of_its_object()
    {
        // Review R6-Z01: a reference of another generation than its object's is a broken cross-reference for pdf.js, in
        // the signed version and in the update alike.
        Assert.Equal(PdfCheck.Accepted, Check(FormSigner, basis: FormBasis()));
        Assert.Equal(PdfCheck.Malformed, Check(FormSigner, basis: FormBasis("<< /Fm 15 1 R >>")));
        Assert.Equal(PdfCheck.Accepted, ValidationData(LongTerm));
        Assert.Equal(PdfCheck.Malformed, ValidationData([LongTerm[0], (11, "<< /Type /DSS /Certs [12 1 R] /OCSPs [13 0 R] >>"), .. LongTerm[2..]]));
    }

    [Fact]
    public void The_trailer_keeps_a_size_above_every_object()
    {
        // The signed version names /Size 8 (objects up to 7), the signature's update /Size 10 (up to 9). A reader ignores
        // an object at or beyond the newest /Size (review R3-X04: PDFium drops it), so a smaller one would hide what the
        // signed version shows, and the signed version's own objects must lie below its /Size.
        var update = PdfFixture.Append(Basis, Trailer, Signer);
        PdfCheck Sized(string size)
        {
            var at = update.LastIndexOf("/Size 10 ", StringComparison.Ordinal);
            var (pdf, range) = PdfFixture.Sign(string.Concat(update.AsSpan(0, at), size, update.AsSpan(at + "/Size 10 ".Length)));
            return PdfIncrement.CheckUpdate(pdf, Basis.Length, range);
        }

        Assert.Equal(PdfCheck.Accepted, Sized("/Size 10 "));
        Assert.Equal(PdfCheck.Accepted, Sized("/Size 40 "));
        Assert.Equal(PdfCheck.Changed, Sized("/Size 9 "));
        Assert.Equal(PdfCheck.Changed, Sized("/Size 7 "));
        Assert.Equal(PdfCheck.Changed, Sized(string.Empty));
        Assert.Equal(PdfCheck.Changed, Sized("/Size 10.0 "));
        Assert.Equal(PdfCheck.Changed, Sized("/Size 7 0 R "));
        Assert.Equal(PdfCheck.Changed, Check(Signature, basis: Basis.Replace("/Size 8 ", "/Size 7 ", StringComparison.Ordinal)));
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

        // The update may have forty revisions, not one more; a smaller limit holds too. Each adds a certificate to the
        // document security store.
        static string Revised(int count)
        {
            var revised = Basis;
            for (var i = 0; i < count; i++)
            {
                var certificates = string.Join(' ', Enumerable.Range(30, i + 1).Select(static n => string.Create(CultureInfo.InvariantCulture, $"{n} 0 R")));
                revised = PdfFixture.Append(revised, Trailer, [(1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> /DSS << /Certs [{certificates}] >> >>"), (30 + i, "<< /Length 4 >> stream\nCERT\nendstream")]);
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
        static string Length(int length) => string.Create(CultureInfo.InvariantCulture, $"/L {length:D10}");
        Assert.Equal(PdfCheck.Accepted, Read(whole.Replace(Placeholder, Length(linearized.Length), StringComparison.Ordinal), linearized.Length));
        Assert.Equal(PdfCheck.Malformed, Read(whole.Replace(Placeholder, Length(whole.Length), StringComparison.Ordinal), linearized.Length));

        // /L in any form a viewer reads as the file's length (review R3-X02: pdf.js takes 1234.0 or +1234 for 1234), a real
        // that is no whole number (PDFium cuts 1234.7 to 1234, pdf.js finds the file not linearized), and an /L that is
        // no number are refused; a stale /L written as a whole real stays ignored, one that is no whole number is not.
        static string Written(string value) => ("/L " + value).PadRight(Placeholder.Length);
        static string WithL(string text, string value) => text.Replace(Placeholder, Written(value), StringComparison.Ordinal);
        var size = whole.Length.ToString(CultureInfo.InvariantCulture);
        var stale = linearized.Length.ToString(CultureInfo.InvariantCulture);
        foreach (var value in (string[])[size + ".0", size + ".", "+" + size, "0" + size, size + ".7", stale + ".5", "5 0 R", "(" + size + ")", "/L"])
        {
            Assert.True(Read(WithL(whole, value), linearized.Length) == PdfCheck.Malformed, value);
        }

        Assert.Equal(PdfCheck.Accepted, Read(WithL(whole, stale + ".0"), linearized.Length));
        Assert.Equal(PdfCheck.Accepted, Read(WithL(whole, "+" + stale), linearized.Length));

        // The first object's header is read with its numbers in any form, as pdf.js reads it: its /L follows the same
        // rules. (No section lists the object, so only the linearization check reads it.)
        var unlisted = BasisOf([], first: (99, $"<< /Linearized 1 {Placeholder} /O 3 /E 0 /N 1 /T 0 /H [0 0] >>"));
        unlisted = unlisted.Replace(Entry(99, PdfFixture.OffsetOf(unlisted, 99)), string.Empty, StringComparison.Ordinal);
        string Headed(string header, bool claimsWhole)
        {
            var text = Encoding.Latin1.GetString(PdfFixture.Sign(PdfFixture.Append(unlisted, Trailer, Signer)).Pdf).Replace("\n99 0 obj\n", $"\n{header}\n", StringComparison.Ordinal);
            return WithL(text, (claimsWhole ? text.Length : unlisted.Length).ToString(CultureInfo.InvariantCulture));
        }

        foreach (var header in (string[])["99 0 obj", "9. 0 obj", "-9 0 obj", "9 .0 obj", "9 +0 obj"])
        {
            Assert.True(Read(Headed(header, claimsWhole: false), unlisted.Length) == PdfCheck.Accepted, header);
            Assert.True(Read(Headed(header, claimsWhole: true), unlisted.Length) == PdfCheck.Malformed, header);
        }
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
    private static PdfInspected Inspect(byte[] pdf, PdfByteRange range)
    {
        using var inspection = new PdfInspection(PdfLimits.Default);
        return inspection.Check(pdf, Basis.Length, range);
    }

    /// <summary>
    /// The verdict and its part of a check.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <returns>The verdict and its part.</returns>
    private static (PdfCheck Verdict, PdfPart Part) Verdict(PdfInspected check) => (check.Verdict, check.Part);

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
    /// Appends validation data whose new certificate (object 21, in a new store) holds in its data a whole revision that
    /// changes the page's content to "Pay 900": its definition, a table listing it and a trailer whose <c>/Prev</c> is
    /// the file's last table. No viewer reaches it unless a <c>startxref</c> names it (review R6-V01).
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
        var text = PdfFixture.Append(
            pdf,
            Trailer,
            [
                (21, string.Create(CultureInfo.InvariantCulture, $"<< /Length {data.Length} >> stream\n{data}\nendstream")),
                (1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R 8 0 R] /SigFlags 3 >> /DSS 22 0 R >>"),
                (22, "<< /Type /DSS /Certs [12 0 R 21 0 R] /OCSPs [13 0 R] >>"),
            ]);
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

    /// <summary>
    /// The signed version of the free-entry attack (review R3-X01): its page draws the form 15 ("Pay 100") through the
    /// dictionary 16.
    /// </summary>
    /// <param name="dictionary">The dictionary 16.</param>
    /// <returns>The file as text.</returns>
    private static string FormBasis(string dictionary = "<< /Fm 15 0 R >>") => BasisOf(
    [
        (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> /XObject 16 0 R >> /Annots [6 0 R] >>"),
        (4, PdfFixture.Stream(string.Empty, "q /Fm Do Q"u8.ToArray())),
        (15, PdfFixture.Stream("/Type /XObject /Subtype /Form /BBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >>", "BT /F1 12 Tf 10 800 Td (Pay 100) Tj ET"u8.ToArray())),
        (16, dictionary),
    ]);

    /// <summary>
    /// A form that paints the page white and says "Pay 900".
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <returns>The object.</returns>
    private static (int Number, string Body) FormPay900(int number) => (number, PdfFixture.Stream(
        "/Type /XObject /Subtype /Form /BBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >>",
        "1 1 1 rg 0 0 595 842 re f 0 g BT /F1 12 Tf 10 800 Td (Pay 900) Tj ET"u8.ToArray()));

    /// <summary>
    /// Signs a signed version with <see cref="FormSigner"/> and appends an update after the signed bytes.
    /// </summary>
    /// <param name="basis">The signed version.</param>
    /// <param name="then">The objects of the update after the signed bytes.</param>
    /// <returns>The file and the length of its signed bytes.</returns>
    private static (byte[] Pdf, int SignedLength) SignedThen(string basis, (int Number, string Body)[] then)
    {
        var (signed, _) = PdfFixture.Sign(PdfFixture.Append(basis, Trailer, FormSigner));
        return (Encoding.Latin1.GetBytes(PdfFixture.Append(Encoding.Latin1.GetString(signed), Trailer, then)), signed.Length);
    }

    /// <summary>
    /// Checks validation data appended to the signed version.
    /// </summary>
    /// <param name="objects">The objects of the validation data.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck ValidationData((int Number, string Body)[] objects)
    {
        var (pdf, signedLength, _) = Validated(objects);
        return PdfIncrement.CheckValidationData(pdf, signedLength);
    }

    /// <summary>
    /// A subsection of a table with one free entry.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="generation">The entry's generation.</param>
    /// <returns>The subsection.</returns>
    private static string Free(int number, int generation) => string.Create(CultureInfo.InvariantCulture, $"{number} 1\n0000000000 {generation:D5} f \n");

    /// <summary>
    /// The signed version whose table has one more subsection of a single row, as Quartz and Skia write the row of a
    /// number they reserved and never wrote (review R6-D02), and a <c>/Size</c> above that number.
    /// </summary>
    /// <param name="number">The number of the row.</param>
    /// <param name="row">The row.</param>
    /// <returns>The file as text.</returns>
    private static string Reserving(int number, string row = "0000000000 00000 n ") => Basis
        .Replace("trailer\n", string.Create(CultureInfo.InvariantCulture, $"{number} 1\n{row}\ntrailer\n"), StringComparison.Ordinal)
        .Replace("/Size 8 ", string.Create(CultureInfo.InvariantCulture, $"/Size {number + 1} "), StringComparison.Ordinal);

    /// <summary>
    /// Appends a revision as newer writers save a file (review R6-D02): the object stream 30 holding the object 31 and
    /// the cross-reference stream 32 listing the three.
    /// </summary>
    /// <param name="extends">More entries of the object stream's dictionary: its <c>/Extends</c>, or nothing.</param>
    /// <param name="basis">The file so far; the signed version when left out.</param>
    /// <returns>The file as text.</returns>
    private static string WithObjectStream(string extends, string? basis = null)
    {
        basis ??= Basis;
        var text = new StringBuilder(basis);
        var container = text.Length;
        text.Append("30 0 obj\n")
            .Append(PdfFixture.Stream("/Type /ObjStm /N 1 /First 5 " + extends, "31 0 null"u8.ToArray()))
            .Append("\nendobj\n");
        var table = text.Length;
        byte[] rows = [.. XrefRow(1, container, 0), .. XrefRow(2, 30, 0), .. XrefRow(1, table, 0)];
        return text.Append("32 0 obj\n")
            .Append(PdfFixture.Stream(
                string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 33 /Prev {PdfFixture.StartXref(basis)} {Trailer} /W [1 4 2] /Index [30 3]"),
                rows))
            .Append(CultureInfo.InvariantCulture, $"\nendobj\nstartxref\n{table}\n%%EOF\n")
            .ToString();
    }

    /// <summary>
    /// Writes the last definition of an object of a file as generation 1, with its entry.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <param name="number">The object number.</param>
    /// <returns>The file as text.</returns>
    private static string Regenerated(string text, int number)
    {
        var at = PdfFixture.OffsetOf(text, number);
        var header = string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj");
        text = text.Replace(
            string.Create(CultureInfo.InvariantCulture, $"{number} 1\n{at:D10} 00000 n "),
            string.Create(CultureInfo.InvariantCulture, $"{number} 1\n{at:D10} 00001 n "),
            StringComparison.Ordinal);
        return string.Concat(text.AsSpan(0, at), string.Create(CultureInfo.InvariantCulture, $"{number} 1 obj"), text.AsSpan(at + header.Length));
    }

    /// <summary>
    /// Writes the last definition of an object of a <see cref="StreamRevision"/> as generation 1, with its row.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <param name="number">The object number.</param>
    /// <returns>The file as text.</returns>
    private static string RegeneratedInStream(string text, int number)
    {
        var at = PdfFixture.OffsetOf(text, number);
        var header = string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj");
        var row = text.LastIndexOf(Encoding.Latin1.GetString(XrefRow(1, at, 0)), StringComparison.Ordinal);
        Assert.True(row > at, "the object's row");
        text = string.Concat(text.AsSpan(0, row), Encoding.Latin1.GetString(XrefRow(1, at, 1)), text.AsSpan(row + 7));
        return string.Concat(text.AsSpan(0, at), string.Create(CultureInfo.InvariantCulture, $"{number} 1 obj"), text.AsSpan(at + header.Length));
    }

    /// <summary>
    /// Appends a hybrid revision to the signed version of <see cref="FormBasis"/>: the dictionary 16 defined again, a
    /// cross-reference stream (object 20) listing 16 and a table listing 16 whose trailer names the stream as its
    /// <c>/XRefStm</c>.
    /// </summary>
    /// <param name="basis">The file so far.</param>
    /// <param name="table">Where the table puts 16: free (null), at its new definition (-1) or at an offset.</param>
    /// <param name="stream">Whether the stream puts 16 at its new definition (else it lists it free).</param>
    /// <returns>The file as text.</returns>
    private static string Hybrid(string basis, int? table, bool stream)
    {
        var text = new StringBuilder(basis);
        var defined = text.Length;
        text.Append("16 0 obj\n<< /Fm 15 0 R >>\nendobj\n");
        var at = text.Length;
        text.Append("20 0 obj\n").Append(PdfFixture.Stream("/Type /XRef /Size 21 /W [1 4 2] /Index [16 1]", stream ? XrefRow(1, defined, 0) : XrefRow(0, 0, 1))).Append("\nendobj\n");
        var xref = text.Length;
        var entry = table switch
        {
            null => "0000000000 00001 f ",
            -1 => string.Create(CultureInfo.InvariantCulture, $"{defined:D10} 00000 n "),
            var offset => string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n "),
        };
        return text.Append(CultureInfo.InvariantCulture, $"xref\n16 1\n{entry}\ntrailer\n<< /Size 21 /Prev {PdfFixture.StartXref(basis)} /XRefStm {at} {Trailer} >>\nstartxref\n{xref}\n%%EOF\n").ToString();
    }

    /// <summary>
    /// Appends a revision whose only section is a cross-reference stream (object 20, listing itself) freeing 16.
    /// </summary>
    /// <param name="basis">The file so far.</param>
    /// <returns>The file as text.</returns>
    private static string FreedByStream(string basis)
    {
        var dictionary = string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 21 /W [1 4 2] /Index [16 1 20 1] /Prev {PdfFixture.StartXref(basis)} {Trailer}");
        byte[] rows = [.. XrefRow(0, 0, 1), .. XrefRow(1, basis.Length, 0)];
        return string.Concat(basis, "20 0 obj\n", PdfFixture.Stream(dictionary, rows), string.Create(CultureInfo.InvariantCulture, $"\nendobj\nstartxref\n{basis.Length}\n%%EOF\n"));
    }

    /// <summary>
    /// Appends a revision written as newer writers do: plain objects, an object stream holding others and a
    /// cross-reference stream listing them all and itself (no table).
    /// </summary>
    /// <param name="pdf">The file so far.</param>
    /// <param name="objects">The plain objects.</param>
    /// <param name="compressed">The objects of the object stream.</param>
    /// <param name="container">The number of the object stream; the cross-reference stream takes the next one.</param>
    /// <param name="unlisted">A number of the object stream the cross-reference stream leaves out, if any.</param>
    /// <param name="gap">What stands between the object stream's header and its first object.</param>
    /// <returns>The file as text.</returns>
    private static string StreamRevision(
        string pdf,
        (int Number, string Body)[] objects,
        (int Number, string Body)[] compressed,
        int container,
        int? unlisted = null,
        string gap = "")
    {
        var text = new StringBuilder(pdf);
        var rows = new SortedDictionary<int, byte[]>();
        foreach (var (number, body) in objects)
        {
            rows[number] = XrefRow(1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var header = new StringBuilder();
        var bodies = new StringBuilder();
        for (var i = 0; i < compressed.Length; i++)
        {
            header.Append(CultureInfo.InvariantCulture, $"{compressed[i].Number} {bodies.Length} ");
            bodies.Append(compressed[i].Body).Append(' ');
            if (compressed[i].Number != unlisted)
            {
                rows[compressed[i].Number] = XrefRow(2, container, i);
            }
        }

        header.Append(gap);

        rows[container] = XrefRow(1, text.Length, 0);
        var data = Encoding.Latin1.GetBytes(header.ToString() + bodies);
        text.Append(CultureInfo.InvariantCulture, $"{container} 0 obj\n")
            .Append(PdfFixture.Stream(string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N {compressed.Length} /First {header.Length}"), data))
            .Append("\nendobj\n");

        var at = text.Length;
        rows[container + 1] = XrefRow(1, at, 0);
        var index = string.Join(' ', rows.Keys.Select(static n => string.Create(CultureInfo.InvariantCulture, $"{n} 1")));
        var size = Math.Max(PdfFixture.SizeOf(pdf), container + 2);
        var dictionary = string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {size} /Prev {PdfFixture.StartXref(pdf)} {Trailer} /W [1 4 2] /Index [{index}]");
        return text.Append(CultureInfo.InvariantCulture, $"{container + 1} 0 obj\n")
            .Append(PdfFixture.Stream(dictionary, [.. rows.Values.SelectMany(static r => r)]))
            .Append(CultureInfo.InvariantCulture, $"\nendobj\nstartxref\n{at}\n%%EOF\n")
            .ToString();
    }

    /// <summary>
    /// A row of a cross-reference stream of widths <c>[1 4 2]</c>.
    /// </summary>
    /// <param name="kind">The type (0 free, 1 in the file, 2 in an object stream).</param>
    /// <param name="second">The offset or the object stream's number.</param>
    /// <param name="third">The generation or the index.</param>
    /// <returns>The row.</returns>
    private static byte[] XrefRow(byte kind, int second, int third) =>
        [kind, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third];
}
