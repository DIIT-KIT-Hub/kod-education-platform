using System.IO.Compression;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The server's verification of XML signatures (XAdES, ETSI EN 319 132-1) with real signatures of a test certification
/// authority's keys: a standalone XAdES file — detached over the files beside it or enveloping them in objects —, the
/// signatures file of ASiC-S and ASiC-E containers and a container appended by the next signer; the signature value,
/// every reference's digest, the signed properties that name the signer's certificate, the identifiers a reference may
/// point at (signature wrapping), the signature time-stamp, and the certificate checks the other formats get too.
/// </summary>
public sealed class XadesSignatureTests : IDisposable
{
    /// <summary>
    /// The document every test signs.
    /// </summary>
    private static readonly byte[] Document = Encoding.UTF8.GetBytes("Наказ № 1 про організацію документообігу");

    /// <summary>
    /// An annex signed with the document.
    /// </summary>
    private static readonly byte[] Annex = Encoding.UTF8.GetBytes("Додаток до наказу");

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The structure checks of signed PDFs (unused by XML, needed by the verifier).
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// The signer's qualified ECDSA certificate from the trusted authority.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesSignatureTests"/> class.
    /// </summary>
    public XadesSignatureTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
    }

    [Fact]
    public void A_detached_signature_of_the_signer_is_verified_on_the_server_with_its_signing_time()
    {
        var signedAt = Now.AddMinutes(-2);
        var result = Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { SigningTime = signedAt })));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(SignatureCheck.Server, result.Value.Check);
        Assert.Equal("Шевченко Тарас Григорович", result.Value.Certificate.SubjectFullName);
        Assert.Equal(_signer.SerialNumber, result.Value.Certificate.SerialNumber);
        Assert.Equal(signedAt.ToUnixTimeSeconds(), result.Value.SignedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void An_enveloped_signature_signs_the_xml_document_it_lies_in_whatever_its_declaration()
    {
        const string Order = "<document>\n  <title>Наказ № 1</title>\n</document>";
        var registered = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + Order + "\n");
        var signed = XadesFixture.EnvelopedIn(Order, XadesFixture.Signature(_signer, [("наказ.xml", Encoding.UTF8.GetBytes(Order))], new XadesOptions { Enveloped = true }));

        var result = Verifier().Verify(Evidence(signed, document: registered));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(SignatureCheck.Server, result.Value.Check);

        // Another document, or the signed one changed inside the signature file, is not the registered document.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(signed, document: Encoding.UTF8.GetBytes(Order.Replace("№ 1", "№ 2", StringComparison.Ordinal))))));
        var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(signed).Replace("№ 1", "№ 2", StringComparison.Ordinal));
        Assert.False(Verifier().Verify(Evidence(changed, document: registered)).IsSuccess);
        Assert.False(Verifier().Verify(Evidence(changed, document: Encoding.UTF8.GetBytes(Order.Replace("№ 1", "№ 2", StringComparison.Ordinal)))).IsSuccess);

        // A signature that is the whole document signs nothing it lies in.
        Assert.False(Verifier().Verify(Evidence(XadesFixture.File(XadesFixture.Signature(_signer, [("наказ.xml", Encoding.UTF8.GetBytes(Order))], new XadesOptions { Enveloped = true })), document: registered)).IsSuccess);
    }

    [Fact]
    public void An_rsa_signature_and_an_escaped_file_name_are_verified_too()
    {
        using var rsa = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), rsa: true);

        var result = Verifier().Verify(Evidence(Xml(rsa, new XadesOptions { EscapeNames = true })));

        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_signature_holding_its_file_in_an_object_is_verified(bool base64)
    {
        var options = new XadesOptions { Enveloping = true, Base64 = base64 };

        var result = Verifier().Verify(Evidence(Xml(_signer, options)));

        Assert.True(result.IsSuccess, result.Error?.Message);

        // The object must hold the document itself.
        var other = XadesFixture.File(XadesFixture.Signature(_signer, [("наказ.txt", Annex)], options));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(other))));
    }

    [Fact]
    public void A_signature_of_other_bytes_or_other_files_is_of_another_document()
    {
        // Other bytes of the file, a file the signature does not name among several, a file left out, one too many.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(Xml(_signer), document: Annex))));
        var both = XadesFixture.File(XadesFixture.Signature(_signer, [("наказ.txt", Document), ("додаток.txt", Annex)]));
        Assert.True(Verifier().Verify(Several(both, ("наказ.txt", Document), ("додаток.txt", Annex))).IsSuccess);
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(both, ("наказ.txt", Document), ("інше.txt", Annex)))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(both, ("наказ.txt", Document), ("додаток.txt", Document)))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(Xml(_signer), ("наказ.txt", Document), ("додаток.txt", Annex)))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(both))));
    }

    [Fact]
    public void A_changed_value_or_signed_property_invalidates_the_signature()
    {
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { SigningTime = Now.AddMinutes(-1) });

        // A signing time changed after signing, a value of another signature.
        var time = Now.AddMinutes(-1).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        var later = signature.Replace(time, Now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.NotEqual(signature, later);
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(XadesFixture.File(later)))));

        var another = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { SigningTime = Now.AddMinutes(-3) });
        var swapped = signature[..signature.IndexOf("<ds:SignatureValue", StringComparison.Ordinal)]
            + another[another.IndexOf("<ds:SignatureValue", StringComparison.Ordinal)..another.IndexOf("<ds:KeyInfo", StringComparison.Ordinal)]
            + signature[signature.IndexOf("<ds:KeyInfo", StringComparison.Ordinal)..];
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(XadesFixture.File(swapped)))));
    }

    [Fact]
    public void The_signed_properties_must_be_signed_and_name_the_signers_certificate()
    {
        using var other = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));

        // Properties no reference covers, properties naming a certificate the signature does not carry.
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { CoverProperties = false })))));
        Assert.Equal("signature_certificate", Code(Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { NamedCertificate = other })))));

        // Properties naming another certificate it carries: the value is not of that certificate's key.
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { NamedCertificate = other, Carried = [other] })))));
    }

    [Fact]
    public void A_reference_to_an_identifier_two_elements_have_is_refused()
    {
        // Signature wrapping: a second element with the identifier of the signed properties.
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        var wrapped = signature.Replace("</ds:Signature>", "<ds:Object><x Id=\"SP-S1\">інше</x></ds:Object></ds:Signature>", StringComparison.Ordinal);

        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(XadesFixture.File(wrapped)))));
    }

    [Fact]
    public void The_certificate_is_checked_as_for_every_format()
    {
        using var forged = TestAuthority.SelfSigned(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        using var expired = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-2), Now.AddDays(-1));

        Assert.Equal("certificate_untrusted", Code(Verifier().Verify(Evidence(Xml(forged)))));
        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(Xml(_signer), taxNumber: "2345678909"))));
        Assert.Equal("certificate_expired", Code(Verifier().Verify(Evidence(Xml(expired)))));
    }

    [Fact]
    public void A_signature_time_stamp_of_a_trusted_authority_is_the_signing_time()
    {
        using var service = TimeStamps.Service(_authority, Now);
        var stampedAt = Now.AddMinutes(-4);

        var stamped = Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { Stamp = value => TimeStamps.Token(value, service, stampedAt) })));
        Assert.True(stamped.IsSuccess, stamped.Error?.Message);
        Assert.Equal(stampedAt.ToUnixTimeSeconds(), stamped.Value.SignedAt.ToUnixTimeSeconds());

        // A token of other bytes stamps nothing of this signature: the signing time of its properties counts.
        var signedAt = Now.AddMinutes(-2);
        var elsewhere = Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { SigningTime = signedAt, Stamp = _ => TimeStamps.Token(Annex, service, stampedAt) })));
        Assert.Equal(signedAt.ToUnixTimeSeconds(), elsewhere.Value!.SignedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void A_signature_method_the_server_does_not_know_is_refused()
    {
        var result = Verifier().Verify(Evidence(Xml(_signer, new XadesOptions { Method = "http://www.w3.org/2001/04/xmldsig-more#gost34310-gost34311" })));

        Assert.Equal("signature_algorithm", Code(result));
    }

    [Fact]
    public void A_file_without_exactly_one_readable_signature_is_refused()
    {
        var one = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        var two = Encoding.UTF8.GetBytes($"<root>{one}{XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S2" })}</root>");

        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(two))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(Encoding.UTF8.GetBytes("<не xml")))));
        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(Encoding.UTF8.GetBytes("<root/>")))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e \"e\">]><x>&e;</x>")))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(Encoding.UTF8.GetBytes($"<ds:Signature xmlns:ds=\"{XadesFixture.Ds}\"/>")))));
        var noCertificate = one[..one.IndexOf("<ds:KeyInfo", StringComparison.Ordinal)] + one[(one.IndexOf("</ds:KeyInfo>", StringComparison.Ordinal) + "</ds:KeyInfo>".Length)..];
        Assert.Equal("signature_certificate", Code(Verifier().Verify(Evidence(XadesFixture.File(noCertificate)))));
    }

    [Fact]
    public void An_asic_s_container_with_a_xades_signature_is_verified()
    {
        var container = Asic(
            ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")),
            ("наказ.txt", Document),
            ("META-INF/signatures.xml", XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)]))));

        var result = Verifier().Verify(Evidence(container, SignatureFormat.AsicS));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("Шевченко Тарас Григорович", result.Value.Certificate.SubjectFullName);

        // A signature of another name in the container signs another file.
        var renamed = Asic(("наказ.txt", Document), ("META-INF/signatures.xml", XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("a.txt", Document), ("b.txt", Document)]))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(renamed, SignatureFormat.AsicS))));
    }

    [Fact]
    public void An_asic_e_container_with_a_xades_signature_of_several_files_is_verified_against_every_one()
    {
        var signatures = XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document), ("додаток.txt", Annex)]));
        var container = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")), ("наказ.txt", Document), ("додаток.txt", Annex), ("META-INF/signatures001.xml", signatures));

        var result = Verifier().Verify(Several(container, ("наказ.txt", Document), ("додаток.txt", Annex)) with { Format = SignatureFormat.AsicE });
        Assert.True(result.IsSuccess, result.Error?.Message);

        // A data file the signature does not cover.
        var more = Asic(("наказ.txt", Document), ("додаток.txt", Annex), ("інше.txt", Annex), ("META-INF/signatures001.xml", signatures));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(more, ("наказ.txt", Document), ("додаток.txt", Annex), ("інше.txt", Annex)) with { Format = SignatureFormat.AsicE })));
    }

    [Fact]
    public void An_appended_asic_e_container_adds_one_xades_signature_and_keeps_the_earlier_ones()
    {
        using var first = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович", "2345678909"), Now.AddYears(-1), Now.AddYears(1));
        var earlier = XadesFixture.Signature(first, [("наказ.txt", Document)], new XadesOptions { Id = "S1" });
        var mine = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S2" });
        (string, byte[])[] data = [("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")), ("наказ.txt", Document)];
        var previous = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(earlier))]);

        // In the same signatures file, or in a file of its own.
        var grown = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(earlier, mine))]);
        var beside = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(earlier)), ("META-INF/signatures002.xml", XadesFixture.SignaturesFile(mine))]);
        foreach (var appended in new[] { grown, beside })
        {
            var result = Verifier().Verify(Evidence(appended, SignatureFormat.AsicE, previous));
            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal("Шевченко Тарас Григорович", result.Value.Certificate.SubjectFullName);
        }

        // The earlier signature dropped or replaced, two new signatures, nothing new.
        var dropped = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(mine))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(dropped, SignatureFormat.AsicE, previous))));
        var twice = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S3", SigningTime = Now.AddMinutes(-3) });
        var two = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(earlier, mine, twice))]);
        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(two, SignatureFormat.AsicE, previous))));
        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(previous, SignatureFormat.AsicE, previous))));

        // The earlier signature kept with its value but changed outside it (review H2: what it carries unsigned).
        var touched = earlier.Replace("</ds:Signature>", "<ds:Object>додано</ds:Object></ds:Signature>", StringComparison.Ordinal);
        var changed = Asic([.. data, ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(touched, mine))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(changed, SignatureFormat.AsicE, previous))));
    }

    [Fact]
    public void Xml_beyond_its_limits_is_refused_as_too_complex()
    {
        // Review R3-Q03. The signature itself and with a thousand harmless elements in an object of its own is verified.
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        var padded = signature.Replace("</ds:Signature>", $"<ds:Object>{string.Concat(Enumerable.Repeat("<a/>", 1000))}</ds:Object></ds:Signature>", StringComparison.Ordinal);
        Assert.True(Verifier().Verify(Evidence(XadesFixture.File(padded))).IsSuccess);

        // Nesting deeper than the canonicalization may recurse into, more references or objects than a signature has.
        var deep = signature.Replace("</ds:Signature>", $"<ds:Object>{string.Concat(Enumerable.Repeat("<a>", 100))}{string.Concat(Enumerable.Repeat("</a>", 100))}</ds:Object></ds:Signature>", StringComparison.Ordinal);
        var references = signature.Replace(
            "</ds:SignedInfo>",
            string.Concat(Enumerable.Range(0, 300).Select(static i => $"<ds:Reference URI=\"#r{i}\"><ds:DigestMethod Algorithm=\"{XadesFixture.Sha256}\"/><ds:DigestValue>AA==</ds:DigestValue></ds:Reference>")) + "</ds:SignedInfo>",
            StringComparison.Ordinal);
        var objects = signature.Replace("</ds:Signature>", string.Concat(Enumerable.Repeat("<ds:Object/>", 300)) + "</ds:Signature>", StringComparison.Ordinal);
        foreach (var file in new[] { deep, references, objects })
        {
            AssertTooComplex(Verifier().Verify(Evidence(XadesFixture.File(file))));
        }

        // The file signing tool's several files, the signatures file of an ASiC container.
        AssertTooComplex(Verifier().Verify(Several(XadesFixture.File(references), ("наказ.txt", Document))));
        var container = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signatures.xml", XadesFixture.SignaturesFile(deep)));
        AssertTooComplex(Verifier().Verify(Evidence(container, SignatureFormat.AsicS)));

        // More characters than the signed files and the overhead allow, more nodes than a check reads, a check that
        // outlives its deadline, more bytes canonicalized, decoded and hashed than a check may process (review R3-V02).
        XadesLimits[] limits =
        [
            XadesLimits.Default with { MaxOverheadCharacters = 1024 },
            XadesLimits.Default with { MaxNodes = 500 },
            XadesLimits.Default with { Deadline = TimeSpan.Zero },
            XadesLimits.Default with { MaxProcessedBytes = 1024, ProcessedPerSignedByte = 0 },
        ];
        foreach (var limit in limits)
        {
            using var inspection = new XadesInspection(limit);
            AssertTooComplex(new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, inspection).Verify(Evidence(XadesFixture.File(padded))));
        }
    }

    [Fact]
    public void References_repeating_one_huge_object_are_refused_before_it_is_processed()
    {
        // Review R3-V02: two hundred references of the signed properties' type to one object of eight million characters
        // with the base64 transform had the object decoded and hashed for every one of them, the clock read too seldom
        // to stop it. A reference repeating another is refused at once.
        const int HugeLength = 8 * 1024 * 1024;
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        var huge = $"<ds:Object Id=\"huge\">{new string('A', HugeLength)}</ds:Object></ds:Signature>";
        var typed = HugeReference("Type=\"http://uri.etsi.org/01903#SignedProperties\" ");
        var repeated = signature
            .Replace("</ds:SignedInfo>", string.Concat(Enumerable.Repeat(typed, 200)) + "</ds:SignedInfo>", StringComparison.Ordinal)
            .Replace("</ds:Signature>", huge, StringComparison.Ordinal);

        // Measured by the work, not the clock (review R7-Y04: five seconds of a loaded build machine failed it now and
        // then): the check refuses before the object is decoded even once, so its transforms and digests count fewer bytes
        // than the object has — decoding it for every reference counted it again and again until the budget ran out.
        using (var counted = new XadesInspection(XadesLimits.Default))
        {
            AssertTooComplex(new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, counted).Verify(Evidence(XadesFixture.File(repeated))));
            Assert.True(counted.ProcessedBytes < HugeLength, $"The check processed {counted.ProcessedBytes} bytes.");
        }

        // One reference of the signed properties' type that points at anything else fails the signature before the object
        // is decoded.
        var once = signature
            .Replace("</ds:SignedInfo>", typed + "</ds:SignedInfo>", StringComparison.Ordinal)
            .Replace("</ds:Signature>", huge, StringComparison.Ordinal);
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(XadesFixture.File(once)))));

        // An object a reference binds as a file is decoded within the bytes the check may process: past them the check
        // stops (with the server's limits it is decoded once and is simply no file of the signature).
        var bound = signature
            .Replace("</ds:SignedInfo>", HugeReference(string.Empty) + "</ds:SignedInfo>", StringComparison.Ordinal)
            .Replace("</ds:Signature>", huge, StringComparison.Ordinal);
        using (var counted = new XadesInspection(XadesLimits.Default))
        {
            Assert.Equal("signature_document_mismatch", Code(new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, counted).Verify(Evidence(XadesFixture.File(bound)))));

            // The control of the measure above: an object that is decoded counts at least its own characters.
            Assert.True(counted.ProcessedBytes >= HugeLength, $"The check processed {counted.ProcessedBytes} bytes.");
        }

        using var small = new XadesInspection(XadesLimits.Default with { MaxProcessedBytes = 1024 * 1024 });
        AssertTooComplex(new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, small).Verify(Evidence(XadesFixture.File(bound))));
    }

    [Fact]
    public void An_appended_signatures_file_is_the_previous_one_whole_with_the_new_signature_inserted()
    {
        // Review R3-V03: the earlier signatures were compared by their own markup only, so what surrounds them — the root
        // element, its attributes and namespace declarations (which an earlier signature inherits when canonicalized),
        // their order, the text between them — could change. The previous file must stay whole, the new signature
        // inserted among the root's children with only white space around it.
        using var first = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович", "2345678909"), Now.AddYears(-1), Now.AddYears(1));
        var earlier = XadesFixture.Signature(first, [("наказ.txt", Document)], new XadesOptions { Id = "S1" })
            .Replace("</ds:SignedInfo>", "</ds:SignedInfo>\r\n", StringComparison.Ordinal)
            .Replace("</ds:KeyInfo>", "</ds:KeyInfo>\n", StringComparison.Ordinal);
        var other = XadesFixture.Signature(first, [("наказ.txt", Document)], new XadesOptions { Id = "S0" });
        var mine = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S2" });
        (string, byte[])[] data = [("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")), ("наказ.txt", Document)];
        const string Open = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<asic:XAdESSignatures xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\" xmlns:ds=\"" + XadesFixture.Ds + "\">";
        const string Close = "</asic:XAdESSignatures>\n";
        static byte[] File(string inside, string open = Open) => Encoding.UTF8.GetBytes(open + inside + Close);
        var previous = Asic([.. data, ("META-INF/signatures001.xml", File($"\n\t{other}\n\t{earlier}\n"))]);
        Result<VerifiedSignature> Appended(byte[] signatures) => Verifier().Verify(Evidence(Asic([.. data, ("META-INF/signatures001.xml", signatures)]), SignatureFormat.AsicE, previous));

        // Inserted after the earlier ones, before them or between them, with white space around it or none.
        foreach (var inside in new[] { $"\n\t{other}\n\t{earlier}\n\t{mine}\n", $"\n\t{other}\n\t{earlier}{mine}\n", $"{mine}\r\n\n\t{other}\n\t{earlier}\n", $"\n\t{other}\n\t{mine}\n\t{earlier}\n" })
        {
            var kept = Appended(File(inside));
            Assert.True(kept.IsSuccess, kept.Error?.Message);
            Assert.Equal("Шевченко Тарас Григорович", kept.Value.Certificate.SubjectFullName);
        }

        // The same earlier signatures in a file written otherwise around them: other line breaks, a byte order mark, the
        // root with another attribute or another namespace declaration (an earlier signature canonicalized with the
        // namespaces in scope would change), the earlier signatures reordered, text or a comment between them, the new
        // signature inside an earlier one or taking an identifier the earlier one's references point at.
        var otherRoot = Open.Replace("<asic:XAdESSignatures ", "<asic:XAdESSignatures Id=\"root\" ", StringComparison.Ordinal);
        var otherNamespaces = Open.Replace("\">", "\" xmlns:xades=\"http://uri.etsi.org/01903/v1.3.2#\">", StringComparison.Ordinal);
        var inner = earlier.Replace("</ds:Object>", mine + "</ds:Object>", StringComparison.Ordinal);
        var collision = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S1" });
        byte[][] changed =
        [
            File($"\r\n\t{other}\r\n\t{earlier}\r\n\t{mine}\r\n"),
            [.. Encoding.UTF8.GetPreamble(), .. File($"\n\t{other}\n\t{earlier}\n\t{mine}\n")],
            File($"\n\t{other}\n\t{earlier}\n\t{mine}\n", otherRoot),
            File($"\n\t{other}\n\t{earlier}\n\t{mine}\n", otherNamespaces),
            File($"\n\t{earlier}\n\t{other}\n\t{mine}\n"),
            File($"\n\t{other}\n\t{earlier}\nтекст{mine}\n"),
            File($"\n\t{other}\n\t{earlier}<!-- -->{mine}\n"),
            File($"\n\t{other}\n\t{inner}\n"),
            File($"\n\t{other}\n\t{earlier}\n\t{collision}\n"),
        ];
        foreach (var signatures in changed)
        {
            Assert.Equal("signature_chain", Code(Appended(signatures)));
        }

        // The earlier signature written again with what an XML parser reads as the same (an attribute in other quotes,
        // white space inside a tag, a character reference): it is no longer the signature the previous version holds.
        string[] rewritten =
        [
            earlier.Replace("Id=\"S1\"", "Id='S1'", StringComparison.Ordinal),
            earlier.Replace("<ds:SignatureValue ", "<ds:SignatureValue  ", StringComparison.Ordinal),
            earlier.Replace("<xades:SigningTime>2", "<xades:SigningTime>&#50;", StringComparison.Ordinal),
        ];
        foreach (var rewrite in rewritten)
        {
            Assert.NotEqual(earlier, rewrite);
            Assert.Equal("signature_chain", Code(Appended(File($"\n\t{other}\n\t{rewrite}\n\t{mine}\n"))));
        }

        // Two new signatures inserted together are two new signers; a previous signatures file that is no text of UTF-8
        // (or UTF-16 with its byte order mark) is not read: nothing continues it.
        var twice = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S3", SigningTime = Now.AddMinutes(-3) });
        Assert.Equal("signature_signers", Code(Appended(File($"\n\t{other}\n\t{earlier}\n\t{mine}\n\t{twice}\n"))));
        var latin = Asic([.. data, ("META-INF/signatures001.xml", [.. File($"\n\t{other}\n\t{earlier}\n"), 0xFF])]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(Asic([.. data, ("META-INF/signatures001.xml", File($"\n\t{other}\n\t{earlier}\n\t{mine}\n"))]), SignatureFormat.AsicE, latin))));
    }

    [Fact]
    public void The_signatures_inserted_into_a_file_are_found_as_the_file_writes_them()
    {
        // Review R3-V03: from the start tag's "<" to the end tag's ">", over line breaks of every kind, a ">" inside an
        // attribute value, a nested signature and an empty one; indexes in the order of XadesDocument.Signatures.
        const string Outer = "<ds:Signature Id=\"a\" Note='x > y'>\r\n<ds:Object>\r<ds:Signature Id=\"in\"/>\n</ds:Object>\r\n</ds:Signature >";
        const string Last = "<ds:Signature\n  Id=\"b\"\r\n>тест</ds:Signature\r\n>";
        static string Text(string inside) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<root xmlns:ds=\"{XadesFixture.Ds}\">{inside}</root>";
        var was = Encoding.UTF8.GetBytes(Text($"\n\t{Last}"));
        var now = Encoding.UTF8.GetBytes(Text($"\n\t{Outer}\r{Last}"));
        int[] outerAndInner = [0, 1];
        int[] last = [2];

        Assert.Equal(outerAndInner, XadesDocument.Inserted(was, now, Budget()));
        Assert.Equal(last, XadesDocument.Inserted(Encoding.UTF8.GetBytes(Text($"\n\t{Outer}")), now, Budget()));
        Assert.Equal(3, XadesDocument.Load(now, Budget())!.Signatures.Count);

        // The same byte order mark (UTF-8, or UTF-16 of either order) on both, or none: the same encoding.
        Assert.Equal(outerAndInner, XadesDocument.Inserted([.. Encoding.UTF8.GetPreamble(), .. was], [.. Encoding.UTF8.GetPreamble(), .. now], Budget()));
        static byte[] Utf16(string text) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text.Replace("UTF-8", "UTF-16", StringComparison.Ordinal))];
        Assert.Equal(outerAndInner, XadesDocument.Inserted(Utf16(Text($"\n\t{Last}")), Utf16(Text($"\n\t{Outer}\r{Last}")), Budget()));
        Assert.Null(XadesDocument.Inserted(was, [.. Encoding.UTF8.GetPreamble(), .. now], Budget()));

        // A copy of a signature already there is one signature inserted, wherever it is taken to be.
        Assert.Single(XadesDocument.Inserted(was, Encoding.UTF8.GetBytes(Text($"\n\t{Last}{Last}")), Budget())!);

        // Nothing inserted, something else changed or inserted too, a signature that is no child of the root, bytes that
        // are no UTF-8 and no XML.
        Assert.Null(XadesDocument.Inserted(was, was, Budget()));
        Assert.Null(XadesDocument.Inserted(was, Encoding.UTF8.GetBytes(Text($"\n\t{Outer}\r{Last}<x/>")), Budget()));
        Assert.Null(XadesDocument.Inserted(was, Encoding.UTF8.GetBytes(Text($"\n\t<x>{Outer}</x>{Last}")), Budget()));
        Assert.Null(XadesDocument.Inserted(was, Encoding.UTF8.GetBytes(Text($"\n\t{Last.Replace("тест", "тест" + Outer, StringComparison.Ordinal)}")), Budget()));
        Assert.Null(XadesDocument.Inserted(was, [.. now[..^7], 0xC3, 0x28, .. Encoding.UTF8.GetBytes("</root>")], Budget()));
        Assert.Null(XadesDocument.Inserted(was, Encoding.UTF8.GetBytes(Text($"\n\t{Outer}\r{Last}")[..^7]), Budget()));

        // The characters compared count toward the bytes the check may process.
        Assert.Throws<XadesLimitException>(() => XadesDocument.Inserted(was, now, Budget(XadesLimits.Default with { MaxProcessedBytes = 64, ProcessedPerSignedByte = 0 })));
    }

    [Fact]
    public void A_national_signature_passes_the_servers_structural_checks_before_the_library_is_asked()
    {
        // Review R3-W05: the server's own verification refused a reference of the signed properties' type to anything but
        // the signature's signed properties, but a signature of the national algorithms went to the IIT library with the
        // whole file, and the library canonicalized and hashed whatever such a reference named, without a budget. Every
        // check of the server's verification runs for it too, within the budget, before the library gets a byte.
        const string Dstu = "http://www.w3.org/2001/04/xmldsig-more#dstu4145-dstu7564-256";
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Method = Dstu });
        var library = new NoNationalLibrary();
        DocumentSignatureVerifier WithLibrary(XadesInspection? inspection = null) => new(_authority.Trust, library, _pdf, inspection ?? _xml);

        // A signature the server would process itself reaches the library (which names no signer here).
        Assert.Equal("signature_unverifiable", Code(WithLibrary().Verify(Evidence(XadesFixture.File(signature)))));
        Assert.Equal("XmlSignerAsync", Assert.Single(library.Calls));

        // A reference of the signed properties' type to a huge object, properties no reference covers, a transform the
        // server does not understand, a reference to another signature's signed properties: refused, the library never
        // asked.
        library.Calls.Clear();
        var huge = $"<ds:Object Id=\"huge\">{new string('A', 8 * 1024 * 1024)}</ds:Object></ds:Signature>";
        var typed = signature
            .Replace("</ds:SignedInfo>", HugeReference("Type=\"http://uri.etsi.org/01903#SignedProperties\" ") + "</ds:SignedInfo>", StringComparison.Ordinal)
            .Replace("</ds:Signature>", huge, StringComparison.Ordinal);
        var uncovered = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Method = Dstu, CoverProperties = false });
        var xpath = signature.Replace(
            $"<ds:Transform Algorithm=\"{XadesFixture.ExclusiveC14N}\"/></ds:Transforms>",
            "<ds:Transform Algorithm=\"http://www.w3.org/TR/1999/REC-xpath-19991116\"><ds:XPath>count(//*) &gt; 0</ds:XPath></ds:Transform></ds:Transforms>",
            StringComparison.Ordinal);
        Assert.NotEqual(signature, xpath);
        var otherProperties = signature
            .Replace("URI=\"#SP-S1\"", "URI=\"#SP-S9\"", StringComparison.Ordinal)
            .Replace("</ds:Signature>", $"<ds:Object><xades:SignedProperties xmlns:xades=\"{XadesFixture.XadesNamespace}\" Id=\"SP-S9\"/></ds:Object></ds:Signature>", StringComparison.Ordinal);
        foreach (var refused in new[] { typed, uncovered, xpath, otherProperties })
        {
            Assert.Equal("signature_invalid", Code(WithLibrary().Verify(Evidence(XadesFixture.File(refused)))));
        }

        Assert.Empty(library.Calls);

        // What the server reads of it counts against the budget before the library is asked: past it, too complex.
        var bound = signature
            .Replace("</ds:SignedInfo>", HugeReference(string.Empty) + "</ds:SignedInfo>", StringComparison.Ordinal)
            .Replace("</ds:Signature>", huge, StringComparison.Ordinal);
        using var small = new XadesInspection(XadesLimits.Default with { MaxProcessedBytes = 1024 * 1024 });
        AssertTooComplex(WithLibrary(small).Verify(Evidence(XadesFixture.File(bound))));
        Assert.Empty(library.Calls);
    }

    [Fact]
    public void A_reference_resolves_through_one_index_of_the_identifiers()
    {
        // Many elements with identifiers of their own leave the signature's references as they are; one more element
        // with the identifier of the signed properties still makes the reference name nothing (signature wrapping).
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        var many = signature.Replace("</ds:Signature>", $"<ds:Object>{string.Concat(Enumerable.Range(0, 20_000).Select(static i => $"<a Id=\"x{i}\"/>"))}</ds:Object></ds:Signature>", StringComparison.Ordinal);
        Assert.True(Verifier().Verify(Evidence(XadesFixture.File(many))).IsSuccess);

        var wrapped = many.Replace("<a Id=\"x0\"/>", "<a Id=\"SP-S1\"/>", StringComparison.Ordinal);
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(XadesFixture.File(wrapped)))));
    }

    [Fact]
    public void An_authority_a_xades_signature_carries_is_the_trust_lists_own()
    {
        // Audit SIG-04: the forged authority has the name and the key identifier of the listed one. The provider's library
        // builds the chain of an XML signature from what the file carries, so it never sees such a file.
        using var impostor = _authority.Impostor();
        using var forged = impostor.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        var library = new NoNationalLibrary();
        var verifier = new DocumentSignatureVerifier(_authority.Trust, library, _pdf, _xml);
        const string Dstu = "http://www.w3.org/2001/04/xmldsig-more#dstu4145-dstu7564-256";
        var values = $"<xades:UnsignedProperties><xades:UnsignedSignatureProperties><xades:CertificateValues><xades:EncapsulatedX509Certificate>{Convert.ToBase64String(impostor.Root.RawData)}</xades:EncapsulatedX509Certificate></xades:CertificateValues></xades:UnsignedSignatureProperties></xades:UnsignedProperties></xades:QualifyingProperties>";
        foreach (var signer in new[] { forged, _signer })
        {
            string[] signatures =
            [
                XadesFixture.Signature(signer, [("наказ.txt", Document)], new XadesOptions { Carried = [impostor.Root] }),
                XadesFixture.Signature(signer, [("наказ.txt", Document)], new XadesOptions { Carried = [impostor.Root], Method = Dstu }),
                XadesFixture.Signature(signer, [("наказ.txt", Document)]).Replace("</xades:QualifyingProperties>", values, StringComparison.Ordinal),
            ];
            foreach (var signature in signatures)
            {
                Assert.Equal("certificate_untrusted", Code(verifier.Verify(Evidence(XadesFixture.File(signature)))));
                Assert.Equal("certificate_untrusted", Code(verifier.Verify(Evidence(Asic(("наказ.txt", Document), ("META-INF/signatures.xml", XadesFixture.SignaturesFile(signature))), SignatureFormat.AsicS))));
                Assert.Equal("certificate_untrusted", Code(verifier.Verify(Evidence(Asic(("наказ.txt", Document), ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(signature))), SignatureFormat.AsicE))));
            }
        }

        // Beside the signatures a signatures file holds nothing, a certificate neither (review R3-C02).
        var beside = Encoding.UTF8.GetString(XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)])))
            .Replace("</asic:XAdESSignatures>", $"<ds:X509Certificate>{Convert.ToBase64String(impostor.Root.RawData)}</ds:X509Certificate></asic:XAdESSignatures>", StringComparison.Ordinal);
        Assert.Equal("signature_container", Code(verifier.Verify(Evidence(Asic(("наказ.txt", Document), ("META-INF/signatures.xml", Encoding.UTF8.GetBytes(beside))), SignatureFormat.AsicS))));
        Assert.Empty(library.Calls);

        // The listed authority itself may be carried.
        Assert.True(verifier.Verify(Evidence(Xml(_signer, new XadesOptions { Carried = [_authority.Root] }))).IsSuccess);
    }

    [Fact]
    public void Every_signature_file_of_a_container_is_read_before_the_library_gets_it()
    {
        // Review R3-C02: the library builds chains from the whole container, but only the new signature's certificates were
        // looked at: a forged authority could stand in an earlier signature file.
        using var impostor = _authority.Impostor();
        const string Dstu = "http://www.w3.org/2001/04/xmldsig-more#dstu4145-dstu7564-256";
        var mine = XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S2", Method = Dstu }));
        foreach (var (carried, code, calls) in new[] { (_authority.Root, "signature_unverifiable", 1), (impostor.Root, "certificate_untrusted", 0) })
        {
            var library = new NoNationalLibrary();
            var verifier = new DocumentSignatureVerifier(_authority.Trust, library, _pdf, _xml);
            (string, byte[])[] earlier = [("наказ.txt", Document), ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Carried = [carried] })))];
            var appended = Asic([.. earlier, ("META-INF/signatures002.xml", mine)]);

            Assert.Equal(code, Code(verifier.Verify(Evidence(appended, SignatureFormat.AsicE, Asic(earlier)))));
            Assert.Equal(calls, library.Calls.Count);
        }
    }

    [Fact]
    public void A_signatures_file_holds_signatures_only()
    {
        // Review R3-C02: text, a comment, an instruction or an element beside the signatures is signed by nobody.
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        string? Refusal(string file) => Code(Verifier().Verify(Evidence(Asic(("наказ.txt", Document), ("META-INF/signatures.xml", Encoding.UTF8.GetBytes(file))), SignatureFormat.AsicS)));
        static string Holding(string inside, string after = "") => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<asic:XAdESSignatures xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\">{inside}</asic:XAdESSignatures>{after}";

        Assert.Null(Refusal(Holding($"\n\t{signature}\n", "\n")));
        foreach (var file in new[]
        {
            Holding(signature + "Звільнити"),
            Holding(signature + "<!-- Звільнити -->"),
            Holding(signature + "<?note Звільнити?>"),
            Holding(signature + "<note>Звільнити</note>"),
            Holding($"<note>{signature}</note>"),
            Holding(signature, "<!-- Звільнити -->"),
        })
        {
            Assert.Equal("signature_container", Refusal(file));
        }
    }

    [Fact]
    public void A_container_carries_no_object_its_signature_does_not_cover_r3_d03()
    {
        // Review R3-D03: an object no reference points at travelled in the container under the name of the signature.
        const string End = "</ds:Signature>";
        const string Properties = "</xades:QualifyingProperties>";
        var signature = XadesFixture.Signature(_signer, [("наказ.txt", Document)]);
        string? Refusal(string changed) => Code(Verifier().Verify(Evidence(Asic(("наказ.txt", Document), ("META-INF/signatures.xml", XadesFixture.SignaturesFile(changed))), SignatureFormat.AsicS)));

        Assert.Null(Refusal(signature));
        Assert.Null(Refusal(signature.Replace(End, "\n" + End, StringComparison.Ordinal)));
        foreach (var (place, more) in new[]
        {
            (End, "<ds:Object>Звільнити</ds:Object>" + End),
            (End, "<ds:Object/>" + End),
            (End, "<!-- Звільнити -->" + End),
            (End, "<note>Звільнити</note>" + End),
            (Properties, Properties + "Звільнити"),
            (Properties, Properties + "<note>Звільнити</note>"),
            (Properties, "<note>Звільнити</note>" + Properties),
            (Properties, "<xades:Note>Звільнити</xades:Note>" + Properties),
        })
        {
            Assert.Equal("signature_container", Refusal(signature.Replace(place, more, StringComparison.Ordinal)));
        }

        // An earlier signature of the container is held to the same.
        var earlier = signature.Replace(End, "<ds:Object>Звільнити</ds:Object>" + End, StringComparison.Ordinal);
        (string, byte[])[] previous = [("наказ.txt", Document), ("META-INF/signatures001.xml", XadesFixture.SignaturesFile(earlier))];
        var mine = XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Id = "S2" }));
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(Asic([.. previous, ("META-INF/signatures002.xml", mine)]), SignatureFormat.AsicE, Asic(previous)))));
    }

    [Fact]
    public void An_object_a_reference_points_at_is_covered_r3_d03()
    {
        static bool Covers(string signature)
        {
            var document = XadesDocument.Load(XadesFixture.File(signature), Budget());
            Assert.NotNull(document);
            return XadesSignature.CoversItsObjects(document, document.Signatures[0]);
        }

        var enveloping = XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Enveloping = true });
        Assert.True(Covers(enveloping));

        // The same object under an identifier no reference names, and signed properties no reference points at.
        Assert.False(Covers(enveloping.Replace("Id=\"O0-S1\"", "Id=\"O1-S1\"", StringComparison.Ordinal)));
        Assert.False(Covers(XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { CoverProperties = false })));
    }

    [Fact]
    public void The_level_of_a_xades_signature_follows_what_it_carries()
    {
        using var service = TimeStamps.Service(_authority, Now);
        var answer = StatusFixture.Basic(_authority, _authority.Root, _signer, Now);
        string Signature(bool stamped) => XadesFixture.Signature(_signer, [("наказ.txt", Document)], new XadesOptions { Stamp = stamped ? value => TimeStamps.Token(value, service, Now.AddMinutes(-1)) : null });
        static string Encapsulated(string property, string name, byte[] value) => $"<xades:{property}><xades:{name}>{Convert.ToBase64String(value)}</xades:{name}></xades:{property}>";
        string Certificates() => Encapsulated("CertificateValues", "EncapsulatedX509Certificate", _authority.Root.RawData);
        string Answers() => $"<xades:RevocationValues>{Encapsulated("OCSPValues", "EncapsulatedOCSPValue", answer)}</xades:RevocationValues>";
        string With(params string[] properties) => Signature(stamped: true).Replace("</xades:UnsignedSignatureProperties>", string.Concat(properties) + "</xades:UnsignedSignatureProperties>", StringComparison.Ordinal);
        string? LevelOf(string signature) => Verifier().Verify(Evidence(XadesFixture.File(signature))).Value?.Level;

        Assert.Equal("B-B", LevelOf(Signature(stamped: false)));
        Assert.Equal("B-T", LevelOf(Signature(stamped: true)));
        Assert.Equal("B-T", LevelOf(With(Certificates())));
        Assert.Equal("B-LT", LevelOf(With(Certificates(), Answers())));
        Assert.Equal("B-LTA", LevelOf(With(Certificates(), Answers(), Encapsulated("ArchiveTimeStamp", "EncapsulatedTimeStamp", TimeStamps.Token(Annex, service, Now)))));

        // An archive time-stamp nobody trusts adds nothing.
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamps.Service(stranger, Now);
        Assert.Equal("B-LT", LevelOf(With(Certificates(), Answers(), Encapsulated("ArchiveTimeStamp", "EncapsulatedTimeStamp", TimeStamps.Token(Annex, foreign, Now)))));
        Assert.Equal("signature_level", Code(Verifier().Verify(Evidence(XadesFixture.File(Signature(stamped: false))) with { Level = "B-T" })));
    }

    [Fact]
    public void A_server_busy_with_other_xml_asks_to_try_again()
    {
        var gate = new SemaphoreSlim(1, 1);
        using var inspection = new XadesInspection(XadesLimits.Default with { QueueWait = TimeSpan.Zero }, gate);
        gate.Wait(TestContext.Current.CancellationToken);

        var busy = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, inspection).Verify(Evidence(Xml(_signer)));

        Assert.Equal(DocumentSignatureVerifier.BusyCode, Code(busy));
        Assert.Equal(ErrorType.Unavailable, busy.Error!.Type);
    }

    /// <summary>
    /// Asserts that the server refused XML as too complex to check.
    /// </summary>
    /// <param name="result">The result.</param>
    private static void AssertTooComplex(Result<VerifiedSignature> result)
    {
        Assert.Equal("signature_unreadable", Code(result));
        Assert.Contains("надто складний", result.Error!.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A budget of a check whose stage has begun.
    /// </summary>
    /// <param name="limits">The limits (the server's by default).</param>
    /// <returns>The budget.</returns>
    private static XadesBudget Budget(XadesLimits? limits = null)
    {
        var budget = new XadesBudget(limits ?? XadesLimits.Default, 0);
        budget.Begin();
        return budget;
    }

    /// <summary>
    /// A reference to the object <c>#huge</c> through the base64 transform.
    /// </summary>
    /// <param name="type">The reference's type attribute with a space after it, or nothing.</param>
    /// <returns>The reference.</returns>
    private static string HugeReference(string type)
        => $"<ds:Reference {type}URI=\"#huge\"><ds:Transforms><ds:Transform Algorithm=\"http://www.w3.org/2000/09/xmldsig#base64\"/></ds:Transforms>"
            + $"<ds:DigestMethod Algorithm=\"{XadesFixture.Sha256}\"/><ds:DigestValue>AA==</ds:DigestValue></ds:Reference>";

    /// <summary>
    /// The error code of a refusal.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The code.</returns>
    private static string? Code(Result<VerifiedSignature> result) => result.Error?.Code;

    /// <summary>
    /// The evidence of a signature of the document (named <c>наказ.txt</c>) by Шевченко Тарас Григорович.
    /// </summary>
    /// <param name="signed">The signature file.</param>
    /// <param name="format">The format.</param>
    /// <param name="previous">The previous version.</param>
    /// <param name="document">The document (the default one when null).</param>
    /// <param name="taxNumber">The taxpayer number on the signer's card (the test signer's by default).</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Evidence(byte[] signed, SignatureFormat format = SignatureFormat.XAdES, byte[]? previous = null, byte[]? document = null, string taxNumber = "1234567899")
        => new(format, document ?? Document, signed, previous is null ? null : new ReadOnlyMemory<byte>?(previous), Now.AddDays(-1), Now.AddMinutes(10), Now, taxNumber, FileNames: ["наказ.txt"]);

    /// <summary>
    /// The evidence of a signature of several files with their names (the file signing tool).
    /// </summary>
    /// <param name="signed">The signature file.</param>
    /// <param name="files">The signed files.</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Several(byte[] signed, params (string Name, byte[] Data)[] files)
        => Evidence(signed, document: files[0].Data) with
        {
            Files = [.. files.Select(static f => (ReadOnlyMemory<byte>)f.Data)],
            FileNames = [.. files.Select(static f => f.Name)],
        };

    /// <summary>
    /// Builds a ZIP container.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Asic(params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// A standalone XAdES file of the document signed with a certificate.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="options">How to write the signature.</param>
    /// <returns>The file.</returns>
    private static byte[] Xml(X509Certificate2 certificate, XadesOptions? options = null)
        => XadesFixture.File(XadesFixture.Signature(certificate, [("наказ.txt", Document)], options));

    /// <summary>
    /// The verifier with the test authority as the trust list and no library for the national algorithms.
    /// </summary>
    /// <returns>The verifier.</returns>
    private DocumentSignatureVerifier Verifier() => new(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
}
