using System.IO.Compression;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Signatures;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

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
        Assert.Equal(SignatureCheck.Server, result.Value!.Check);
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
        Assert.Equal(SignatureCheck.Server, result.Value!.Check);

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
        Assert.Equal(stampedAt.ToUnixTimeSeconds(), stamped.Value!.SignedAt.ToUnixTimeSeconds());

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
        Assert.Equal("Шевченко Тарас Григорович", result.Value!.Certificate.SubjectFullName);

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
            Assert.Equal("Шевченко Тарас Григорович", result.Value!.Certificate.SubjectFullName);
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
        // outlives its deadline.
        XadesLimits[] limits =
        [
            XadesLimits.Default with { MaxOverheadCharacters = 1024 },
            XadesLimits.Default with { MaxNodes = 500 },
            XadesLimits.Default with { Deadline = TimeSpan.Zero },
        ];
        foreach (var limit in limits)
        {
            using var inspection = new XadesInspection(limit);
            AssertTooComplex(new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, inspection).Verify(Evidence(XadesFixture.File(padded))));
        }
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

    /// <summary>
    /// A server without the IIT library.
    /// </summary>
    private sealed class NoNationalLibrary : INationalSignatures
    {
        /// <inheritdoc />
        public NationalSignatureResult Verify(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureResult VerifyTimeStamp(byte[] token, byte[] data, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureResult VerifyAsic(byte[] container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public X509Certificate2? XmlSigner(byte[] xml, int index, NationalSignaturePriority priority) => null;

        /// <inheritdoc />
        public NationalSignatureResult VerifyXml(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureState Describe() => throw new NotSupportedException();
    }
}
