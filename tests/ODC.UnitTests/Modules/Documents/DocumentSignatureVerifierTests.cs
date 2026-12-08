using System.Formats.Asn1;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Signatures;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The server's verification of document signatures (review C1, H2, H3) with a test certification authority: the
/// signature value, the certificate (qualified, for signing, of a CA of the trust list, the signer's, in force), the
/// bytes it covers (the document, the PDF byte ranges, the ASiC data file), appended signatures keeping the earlier ones
/// and what the server cannot verify (XAdES) kept or refused by the settings.
/// </summary>
public sealed class DocumentSignatureVerifierTests : IDisposable
{
    /// <summary>
    /// The XML name of SHA-256.
    /// </summary>
    private const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>
    /// The document every test signs.
    /// </summary>
    private static readonly byte[] Document = Encoding.UTF8.GetBytes("Наказ № 1 про організацію документообігу");

    /// <summary>
    /// Bytes that are no signature, no container and no digest of anything.
    /// </summary>
    private static readonly byte[] Garbage = [1, 2, 3];

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>
    /// A PDF document of one empty page tree, read through its cross-reference.
    /// </summary>
    private static readonly string PdfBasis = PdfFixture.Write("/Root 1 0 R", (1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [] /Count 0 >>"));

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The structure checks of signed PDFs.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The signer's qualified certificate from the trusted authority.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentSignatureVerifierTests"/> class.
    /// </summary>
    public DocumentSignatureVerifierTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
    }

    [Fact]
    public void A_signature_of_the_signer_by_a_trusted_authority_is_verified_on_the_server()
    {
        var result = Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer)));

        var verified = result.Value!;
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Check);
        Assert.Equal(_signer.SerialNumber, verified.Certificate.SerialNumber);
        Assert.Equal("Шевченко Тарас Григорович", verified.Certificate.SubjectFullName);
        Assert.Equal(Now.AddMinutes(-1).ToUnixTimeSeconds(), verified.SignedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void An_rsa_signature_is_verified_too()
    {
        using var rsa = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), rsa: true);

        Assert.Equal(SignatureCheck.Server, Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, rsa))).Value!.Check);
    }

    [Fact]
    public void A_self_signed_certificate_with_the_right_name_is_refused()
    {
        using var forged = TestAuthority.SelfSigned(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));

        Assert.Equal("certificate_untrusted", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, forged)))));
    }

    [Fact]
    public void A_signature_of_other_bytes_or_with_a_changed_value_is_refused()
    {
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Encoding.UTF8.GetBytes("Інший наказ"), _signer)))));

        // The signed digest matches the document but the signature value was changed.
        var signature = Cades(Document, _signer);
        var cms = new SignedCms(new ContentInfo(Document), detached: true);
        cms.Decode(signature);
        var value = cms.SignerInfos[0].GetSignature();
        var at = signature.AsSpan().IndexOf(value);
        signature[at + value.Length - 2] ^= 0x01;
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, signature))));
    }

    [Fact]
    public void The_certificate_must_be_the_signers_qualified_signing_certificate_in_force()
    {
        using var other = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        using var encryption = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), usage: X509KeyUsageFlags.DataEncipherment);
        using var unqualified = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), qualified: false);
        using var future = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddDays(1), Now.AddYears(1));

        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, other)))));
        Assert.Equal("certificate_usage", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, encryption)))));
        Assert.Equal("certificate_not_qualified", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, unqualified)))));
        Assert.Equal("certificate_expired", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, future)))));
    }

    [Fact]
    public void A_taxpayer_number_on_the_card_must_be_the_certificates()
    {
        using var namesake = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", "2222222222"), Now.AddYears(-1), Now.AddYears(1));
        using var without = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", taxNumber: null), Now.AddYears(-1), Now.AddYears(1));
        using var renamed = _authority.Issue(TestAuthority.Person("Коваленко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));

        // Without a number on the card the name decides, so a namesake passes the owner check; with one, it is refused.
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, namesake))).IsSuccess);
        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, namesake), taxNumber: "1234567899"))));
        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, without), taxNumber: "1234567899"))));
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer), taxNumber: "1234567899")).IsSuccess);

        // The number identifies the owner even when the name in the certificate is another one (a changed surname).
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, renamed), taxNumber: "1234567899")).IsSuccess);
        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, renamed)))));
    }

    [Fact]
    public void The_taxpayer_number_is_read_from_the_serial_number_or_the_drfo_attribute()
    {
        Assert.Equal("1234567899", DocumentSignatureVerifier.TaxNumberOf(_signer));

        var attributes = new AsnWriter(AsnEncodingRules.DER);
        using (attributes.PushSequence())
        {
            using (attributes.PushSequence())
            {
                attributes.WriteObjectIdentifier("1.2.804.2.1.1.1.11.1.4.1.1");
                using (attributes.PushSetOf())
                {
                    attributes.WriteCharacterString(UniversalTagNumber.PrintableString, "3333333332");
                }
            }
        }

        using var older = _authority.Issue(
            TestAuthority.Person("Шевченко", "Тарас Григорович", taxNumber: null), Now.AddYears(-1), Now.AddYears(1), extensions: new X509Extension("2.5.29.9", attributes.Encode(), false));
        Assert.Equal("3333333332", DocumentSignatureVerifier.TaxNumberOf(older));

        using var none = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", taxNumber: null), Now.AddYears(-1), Now.AddYears(1));
        Assert.Null(DocumentSignatureVerifier.TaxNumberOf(none));

        // A number whose check digit is wrong is no taxpayer number.
        using var wrong = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", "1234567890"), Now.AddYears(-1), Now.AddYears(1));
        Assert.Null(DocumentSignatureVerifier.TaxNumberOf(wrong));
    }

    [Fact]
    public void A_signing_time_before_the_document_or_in_the_future_is_refused()
    {
        Assert.Equal("signature_time", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer, Now.AddDays(-2))))));
        Assert.Equal("signature_time", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer, Now.AddDays(2))))));
    }

    [Fact]
    public void An_appended_signature_keeps_every_earlier_one_and_adds_exactly_one()
    {
        using var first = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        var previous = Cades(Document, first);
        var appended = Cades(Document, _signer, previous: previous);

        var verified = Verifier().Verify(Evidence(SignatureFormat.CAdES, appended, previous));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(_signer.SerialNumber, verified.Value!.Certificate.SerialNumber);

        // A file without the earlier signature, or with two new ones, is not the previous version plus one signature.
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer), previous))));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer, previous: appended), previous))));
    }

    [Fact]
    public void An_enveloped_signature_must_hold_the_document()
    {
        Assert.Equal(SignatureCheck.Server, Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer, detached: false))).Value!.Check);
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Encoding.UTF8.GetBytes("Інше"), _signer, detached: false)))));
    }

    [Fact]
    public void A_pdf_signature_covers_the_whole_file_after_the_document()
    {
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var signed = Pdf(pdf, _signer);

        var verified = Verifier().Verify(Evidence(SignatureFormat.PAdES, signed, document: pdf));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);

        // A changed byte after the signature, a PDF of another document.
        var tampered = (byte[])signed.Clone();
        tampered[^3] = (byte)'X';
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, tampered, document: pdf))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, signed, document: Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF\n")))));
    }

    [Fact]
    public void A_long_term_pdf_signature_may_be_followed_by_its_validation_data()
    {
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var signed = Pdf(pdf, _signer);
        byte[] Store(string catalog) => Encoding.Latin1.GetBytes(PdfFixture.Append(
            Encoding.Latin1.GetString(signed),
            "/Root 1 0 R",
            [(1, catalog), (4, "<< /Type /DSS /Certs [5 0 R] >>"), (5, "<< /Length 4 >> stream\nCERT\nendstream")]));

        var verified = Verifier().Verify(Evidence(SignatureFormat.PAdES, Store("<< /Type /Catalog /Pages 2 0 R /DSS 4 0 R >>"), document: pdf));
        Assert.True(verified.IsSuccess, verified.Error?.Message);

        // The same update with anything but the store changed covers more than the signature does.
        Assert.Equal("signature_coverage", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, Store("<< /Type /Catalog /Pages 2 0 R /DSS 4 0 R /OpenAction 5 0 R >>"), document: pdf))));
    }

    [Fact]
    public void A_long_term_pdf_signature_may_be_followed_by_document_time_stamps_of_a_trusted_authority()
    {
        using var service = TimeStamping(_authority);
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var first = LongTerm(Pdf(pdf, _signer), 4, service);

        var verified = Verifier().Verify(Evidence(SignatureFormat.PAdES, first, document: pdf));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);

        // The next signer signs the whole B-LTA file and adds a time-stamp of their own: a time-stamp is no signer.
        var second = LongTerm(Pdf(first, _signer, number: 9), 10, service);
        var appended = Verifier().Verify(Evidence(SignatureFormat.PAdES, second, previous: first, document: pdf));
        Assert.True(appended.IsSuccess, appended.Error?.Message);

        // A second signature where a time-stamp may stand is a second signer.
        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, Pdf(Pdf(pdf, _signer), _signer, number: 4), document: pdf))));
    }

    [Fact]
    public void A_document_time_stamp_that_is_broken_untrusted_or_hides_a_change_is_refused()
    {
        using var service = TimeStamping(_authority);
        using var stranger = new TestAuthority();
        using var foreign = TimeStamping(stranger);
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var signed = Pdf(pdf, _signer);
        string? Refusal(byte[] file) => Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, file, document: pdf)));

        // No token, a token whose signature was changed, a token of other bytes, one of a certificate not for time-stamping.
        Assert.Equal("signature_timestamp", Refusal(LongTerm(signed, 4, service, token: _ => Garbage)));
        Assert.Equal("signature_timestamp", Refusal(LongTerm(signed, 4, service, token: covered =>
        {
            var token = Token(covered, service, Now);
            token[^1] ^= 1;
            return token;
        })));
        Assert.Equal("signature_timestamp", Refusal(LongTerm(signed, 4, service, token: _ => Token(Document, service, Now))));
        Assert.Equal("signature_timestamp", Refusal(LongTerm(signed, 4, service, token: covered => Token(covered, _signer, Now))));

        // A time-stamping service the trust list does not know.
        Assert.Equal("signature_timestamp_untrusted", Refusal(LongTerm(signed, 4, foreign)));

        // The time-stamp's update changes what the document shows: another page tree, an annotation drawn over it.
        Assert.Equal("signature_pdf_changed", Refusal(LongTerm(signed, 4, service, [(2, "<< /Type /Pages /Kids [] /Count 1 >>")])));
        Assert.Equal("signature_pdf_changed", Refusal(LongTerm(signed, 4, service, [(20, "<< /Type /Annot /Subtype /FreeText /Rect [10 10 90 30] /Contents (900) >>")])));
    }

    [Fact]
    public void A_pdf_too_complex_or_broken_to_read_is_refused_as_unreadable()
    {
        // The signed version nests 300 000 arrays (R3-T02: the recursive reader overflowed the stack), or its
        // cross-reference points nowhere.
        var deep = PdfFixture.Write("/Root 1 0 R", (1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [] /Count 0 /X " + new string('[', 300_000) + new string(']', 300_000) + " >>"));
        var nested = Verifier().Verify(Evidence(SignatureFormat.PAdES, Pdf(Encoding.Latin1.GetBytes(deep), _signer), document: Encoding.Latin1.GetBytes(deep)));
        Assert.Equal("signature_unreadable", Code(nested));
        Assert.Equal(ErrorType.Validation, nested.Error!.Type);
        Assert.Contains("надто складний", nested.Error.Message, StringComparison.Ordinal);

        var broken = Encoding.Latin1.GetBytes(PdfBasis.Replace("startxref\n", "startxref\n1", StringComparison.Ordinal));
        var unreadable = Verifier().Verify(Evidence(SignatureFormat.PAdES, Pdf(broken, _signer), document: broken));
        Assert.Equal("signature_unreadable", Code(unreadable));
        Assert.Contains("перехресних посилань", unreadable.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_busy_with_other_pdfs_asks_to_try_again()
    {
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var gate = new SemaphoreSlim(1, 1);
        using var inspection = new PdfInspection(PdfLimits.Default with { QueueWait = TimeSpan.Zero }, gate);
        gate.Wait(TestContext.Current.CancellationToken);

        var busy = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), inspection).Verify(Evidence(SignatureFormat.PAdES, Pdf(pdf, _signer), document: pdf));
        Assert.Equal(DocumentSignatureVerifier.BusyCode, Code(busy));
        Assert.Equal(ErrorType.Unavailable, busy.Error!.Type);
    }

    [Fact]
    public void An_asic_container_holds_the_document_unchanged()
    {
        var container = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signature.p7s", Cades(Document, _signer)));
        var verified = Verifier().Verify(Evidence(SignatureFormat.AsicS, container));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);

        var other = Asic(("наказ.txt", Encoding.UTF8.GetBytes("Інше")), ("META-INF/signature.p7s", Cades(Encoding.UTF8.GetBytes("Інше"), _signer)));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, other))));
    }

    [Fact]
    public void A_container_with_too_many_entries_is_not_unpacked()
    {
        var entries = Enumerable.Range(0, SafeZip.MaxEntries + 1).Select(static i => ($"META-INF/{i}.xml", new byte[] { 1 })).ToArray();

        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(entries)))));
        Assert.Null(SafeZip.Read(Encoding.ASCII.GetBytes("not a zip")));
    }

    [Fact]
    public void An_xml_signature_the_server_cannot_verify_is_always_refused()
    {
        var xml = Xades(Document, _signer);

        var refused = Verifier().Verify(Evidence(SignatureFormat.XAdES, xml));
        Assert.Equal("signature_unverifiable", Code(refused));
        Assert.Equal(ErrorType.Unavailable, refused.Error!.Type);
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Xades(Encoding.UTF8.GetBytes("Інше"), _signer)))));
    }

    [Fact]
    public void An_asic_e_signature_signs_a_manifest_whose_digest_of_the_document_is_checked()
    {
        var verified = Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("наказ.txt", Sha256, SHA256.HashData(Document)))));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);

        // A digest of other bytes, a manifest of another file.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("наказ.txt", Sha256, SHA256.HashData(Encoding.UTF8.GetBytes("Інше"))))))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("інше.txt", Sha256, SHA256.HashData(Document)))))));
    }

    [Fact]
    public void An_asic_e_container_of_several_files_is_verified_against_every_one_of_them()
    {
        var annex = Encoding.UTF8.GetBytes("Додаток до наказу");
        var other = Encoding.UTF8.GetBytes("Інше");
        var manifest = ManifestOf(("наказ.txt", Document), ("додаток.txt", annex));
        var container = Container(manifest, ("наказ.txt", Document), ("додаток.txt", annex));

        var verified = Verifier().Verify(Several(SignatureFormat.AsicE, container, annex, Document));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value!.Check);

        // A file left out, one too many, another content.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document, annex, annex))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document, other))));

        // A manifest that leaves a file out or names other bytes, an ASiC-S container.
        var partial = ManifestOf(("наказ.txt", Document));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Container(partial, ("наказ.txt", Document), ("додаток.txt", annex)), Document, annex))));
        var wrong = ManifestOf(("наказ.txt", Document), ("додаток.txt", other));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Container(wrong, ("наказ.txt", Document), ("додаток.txt", annex)), Document, annex))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicS, container, Document, annex))));
    }

    [Fact]
    public void A_container_of_several_files_with_a_national_digest_is_refused()
    {
        var annex = Encoding.UTF8.GetBytes("Додаток до наказу");
        var manifest = Encoding.UTF8.GetBytes(
            "<asic:ASiCManifest xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\" xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">"
            + "<asic:SigReference URI=\"META-INF/signature001.p7s\" MimeType=\"application/pkcs7-signature\"/>"
            + $"<asic:DataObjectReference URI=\"наказ.txt\"><ds:DigestMethod Algorithm=\"{Sha256}\"/><ds:DigestValue>{Convert.ToBase64String(SHA256.HashData(Document))}</ds:DigestValue></asic:DataObjectReference>"
            + $"<asic:DataObjectReference URI=\"додаток.txt\"><ds:DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#gost34311\"/><ds:DigestValue>{Convert.ToBase64String(Garbage)}</ds:DigestValue></asic:DataObjectReference>"
            + "</asic:ASiCManifest>");

        var refused = Verifier().Verify(Several(SignatureFormat.AsicE, Container(manifest, ("наказ.txt", Document), ("додаток.txt", annex)), Document, annex));

        Assert.Equal("signature_unverifiable", Code(refused));
    }

    [Fact]
    public void A_manifest_digest_the_server_cannot_compute_is_refused()
    {
        var container = AsicE(Manifest("наказ.txt", "http://www.w3.org/2001/04/xmldsig-more#gost34311", Garbage));

        Assert.Equal("signature_unverifiable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, container))));
    }

    [Fact]
    public void A_container_without_one_readable_signature_with_its_manifest_is_refused()
    {
        var manifest = Manifest("наказ.txt", Sha256, SHA256.HashData(Document));

        // A manifest that is no XML, one without its signature, one of another signature only.
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Encoding.UTF8.GetBytes("<не xml"))))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("наказ.txt", Sha256, SHA256.HashData(Document), signature: null))))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(manifest, "META-INF/signature002.p7s")))));

        // A signature file that is no CMS, no signature at all, two data files.
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(("наказ.txt", Document), ("META-INF/signature001.p7s", Garbage))))));
        Assert.Equal("signature_signers", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(("наказ.txt", Document), ("META-INF/ASiCManifest.xml", manifest))))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(("наказ.txt", Document), ("додаток.txt", Document))))));
    }

    [Fact]
    public void An_appended_asic_e_container_keeps_every_earlier_signature_and_manifest()
    {
        using var first = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        var manifest1 = Manifest("наказ.txt", Sha256, SHA256.HashData(Document));
        var manifest2 = Manifest("наказ.txt", Sha256, SHA256.HashData(Document), "META-INF/signature002.p7s");
        (string, byte[])[] earlier = [("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")), ("наказ.txt", Document), ("META-INF/ASiCManifest001.xml", manifest1), ("META-INF/signature001.p7s", Cades(manifest1, first))];
        var previous = Asic(earlier);
        var appended = Asic([.. earlier, ("META-INF/ASiCManifest002.xml", manifest2), ("META-INF/signature002.p7s", Cades(manifest2, _signer))]);

        var verified = Verifier().Verify(Evidence(SignatureFormat.AsicE, appended, previous));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal("Шевченко Тарас Григорович", verified.Value!.Certificate.SubjectFullName);

        // The earlier manifest changed, the earlier signature replaced, a previous version that is no container.
        var changed = Asic([.. earlier[..2], ("META-INF/ASiCManifest001.xml", manifest2), earlier[3], ("META-INF/ASiCManifest002.xml", manifest2), ("META-INF/signature002.p7s", Cades(manifest2, _signer))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, changed, previous))));
        var replaced = Asic([.. earlier[..3], ("META-INF/signature001.p7s", Cades(manifest1, _signer))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, replaced, previous))));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, appended, Garbage))));

        // The next signer may not drop an earlier signature (or its manifest) while adding their own.
        var dropped = Asic([.. earlier[..3], ("META-INF/ASiCManifest002.xml", manifest2), ("META-INF/signature002.p7s", Cades(manifest2, _signer))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, dropped, previous))));
        var withoutManifest = Asic([.. earlier[..2], earlier[3], ("META-INF/ASiCManifest002.xml", manifest2), ("META-INF/signature002.p7s", Cades(manifest2, _signer))]);
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, withoutManifest, previous))));
    }

    [Fact]
    public void An_xml_signature_needs_a_readable_certificate_and_is_never_kept_unverified()
    {
        var readable = Verifier().Verify(Evidence(SignatureFormat.XAdES, Xades(Document, Convert.ToBase64String(_signer.RawData), Now.AddMinutes(-5))));
        Assert.Equal("signature_unverifiable", Code(readable));

        // XAdES inside an ASiC container: the newest signature of its signatures file.
        var container = Asic(("наказ.txt", Document), ("META-INF/signatures001.xml", Xades(Document, _signer)));
        Assert.Equal("signature_unverifiable", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, container))));

        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Encoding.UTF8.GetBytes("<не xml")))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Encoding.UTF8.GetBytes("<root/>")))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e \"e\">]><x>&e;</x>")))));
        Assert.Equal("signature_certificate", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Xades(Document, (string?)null)))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Xades(Document, "AAAA")))));
    }

    [Fact]
    public void A_time_stamp_of_a_trusted_authority_is_the_signing_time()
    {
        using var service = TimeStamping(_authority);

        var verified = Verifier().Verify(Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), service, Now.AddMinutes(-30))));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(Now.AddMinutes(-30).ToUnixTimeSeconds(), verified.Value!.SignedAt.ToUnixTimeSeconds());

        // A stamp from before the document could be signed refuses the signature.
        Assert.Equal("signature_time", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), service, Now.AddDays(-2))))));
    }

    [Fact]
    public void A_time_stamp_of_an_unknown_authority_or_of_another_signature_is_left_out()
    {
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamping(stranger);
        using var service = TimeStamping(_authority);

        var untrusted = Verifier().Verify(Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), foreign, Now.AddMinutes(-30))));
        var elsewhere = Verifier().Verify(Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), service, Now.AddMinutes(-30), imprint: Garbage)));

        Assert.Equal(Now.AddMinutes(-1).ToUnixTimeSeconds(), untrusted.Value!.SignedAt.ToUnixTimeSeconds());
        Assert.Equal(Now.AddMinutes(-1).ToUnixTimeSeconds(), elsewhere.Value!.SignedAt.ToUnixTimeSeconds());
    }

    [Theory]
    [InlineData("Шевченко Тарас Григорович", true)]
    [InlineData("  ШЕВЧЕНКО   тарас  григорович ", true)]
    [InlineData("Шевченко Тарас", true)]
    [InlineData("Шевченко Тарас Іванович", false)]
    [InlineData("", false)]
    public void The_owner_of_a_certificate_is_matched_by_name(string name, bool matches)
        => Assert.Equal(matches, DocumentSignatureVerifier.BelongsTo(name, "Шевченко", "Тарас", "Григорович"));

    /// <summary>
    /// The error code of a refusal.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The code.</returns>
    private static string? Code(Result<VerifiedSignature> result) => result.Error?.Code;

    /// <summary>
    /// The evidence of a signature of the document by Шевченко Тарас Григорович.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="signed">The signature file.</param>
    /// <param name="previous">The previous version.</param>
    /// <param name="document">The document (the default one when null).</param>
    /// <param name="taxNumber">The taxpayer number on the signer's card, or none.</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Evidence(SignatureFormat format, byte[] signed, byte[]? previous = null, byte[]? document = null, string? taxNumber = null)
        => new(format, document ?? Document, signed, previous is null ? null : new ReadOnlyMemory<byte>?(previous), Now.AddDays(-1), Now.AddMinutes(10), Now, "Шевченко", "Тарас", "Григорович", taxNumber);

    /// <summary>
    /// The evidence of a signature of several files (the file signing tool), the first one being the document.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="signed">The signature file.</param>
    /// <param name="files">The signed files.</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Several(SignatureFormat format, byte[] signed, params byte[][] files)
        => Evidence(format, signed, document: files[0]) with { Files = [.. files.Select(static f => (ReadOnlyMemory<byte>)f)] };

    /// <summary>
    /// Builds an ASiC manifest of several data files with their SHA-256 digests.
    /// </summary>
    /// <param name="files">The data files (name and content).</param>
    /// <returns>The XML.</returns>
    private static byte[] ManifestOf(params (string Name, byte[] Content)[] files) => Encoding.UTF8.GetBytes(
        "<asic:ASiCManifest xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\" xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">"
        + "<asic:SigReference URI=\"META-INF/signature001.p7s\" MimeType=\"application/pkcs7-signature\"/>"
        + string.Concat(files.Select(static f => $"<asic:DataObjectReference URI=\"{f.Name}\"><ds:DigestMethod Algorithm=\"{Sha256}\"/><ds:DigestValue>{Convert.ToBase64String(SHA256.HashData(f.Content))}</ds:DigestValue></asic:DataObjectReference>"))
        + "</asic:ASiCManifest>");

    /// <summary>
    /// Signs bytes with CAdES (SHA-256, a signing time, the signer's certificate only).
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <param name="certificate">The signer's certificate with its key.</param>
    /// <param name="signingTime">The signing time (a minute ago when null).</param>
    /// <param name="previous">An earlier detached signature to add the new one to.</param>
    /// <param name="detached">Whether the bytes stay outside the signature.</param>
    /// <returns>The signature.</returns>
    private static byte[] Cades(byte[] data, X509Certificate2 certificate, DateTimeOffset? signingTime = null, byte[]? previous = null, bool detached = true)
    {
        var cms = new SignedCms(new ContentInfo(data), detached);
        if (previous is not null)
        {
            cms.Decode(previous);
        }

        var signer = new CmsSigner(certificate) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new Pkcs9SigningTime((signingTime ?? Now.AddMinutes(-1)).UtcDateTime));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    /// <summary>
    /// Appends a PAdES-like signature to a PDF: an incremental update with a signature dictionary whose byte range
    /// covers everything but its contents.
    /// </summary>
    /// <param name="pdf">The PDF.</param>
    /// <param name="certificate">The signer's certificate with its key.</param>
    /// <param name="number">The number of the signature dictionary.</param>
    /// <returns>The signed PDF.</returns>
    private static byte[] Pdf(byte[] pdf, X509Certificate2 certificate, int number = 3)
    {
        // The update holds the signature dictionary and ends with its cross-reference, which lists it.
        var update = PdfFixture.Append(
            Encoding.Latin1.GetString(pdf),
            "/Root 1 0 R",
            [(number, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', 16384)}> >>")]);
        var (bytes, range) = PdfFixture.Sign(update);
        var signed = bytes.AsSpan(0, range.FirstLength).ToArray().Concat(bytes.AsSpan(range.SecondOffset).ToArray()).ToArray();
        var hex = Convert.ToHexString(Cades(signed, certificate));
        Encoding.ASCII.GetBytes(hex).CopyTo(bytes, range.FirstLength + 1);
        return bytes;
    }

    /// <summary>
    /// Makes a PAdES B-LTA file of a signed PDF as a signer's library does: the validation data (the catalog with its
    /// store), a document time-stamp over everything before it, then the validation data again.
    /// </summary>
    /// <param name="signed">The signed PDF.</param>
    /// <param name="number">The first free object number.</param>
    /// <param name="service">The certificate of the time-stamping service with its key.</param>
    /// <param name="extra">More objects for the time-stamp's update.</param>
    /// <param name="token">Makes the token of the bytes the time-stamp covers (a token of them when null).</param>
    /// <returns>The file.</returns>
    private static byte[] LongTerm(byte[] signed, int number, X509Certificate2 service, (int Number, string Body)[]? extra = null, Func<byte[], byte[]>? token = null)
    {
        (int, string)[] Store(int at) =>
        [
            (1, $"<< /Type /Catalog /Pages 2 0 R /DSS {at} 0 R >>"),
            (at, $"<< /Type /DSS /Certs [{at + 1} 0 R] >>"),
            (at + 1, "<< /Length 4 >> stream\nCERT\nendstream"),
        ];

        var text = PdfFixture.Append(Encoding.Latin1.GetString(signed), "/Root 1 0 R", Store(number));
        text = PdfFixture.Append(
            text,
            "/Root 1 0 R",
            [(number + 2, $"<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 {PdfFixture.ByteRange} /Contents <{new string('0', 16384)}> >>"), .. extra ?? []]);
        var (bytes, range) = PdfFixture.Sign(text);
        var covered = bytes.AsSpan(0, range.FirstLength).ToArray().Concat(bytes.AsSpan(range.SecondOffset).ToArray()).ToArray();
        var hex = Convert.ToHexString(token?.Invoke(covered) ?? Token(covered, service, Now.AddMinutes(-1)));
        Encoding.ASCII.GetBytes(hex).CopyTo(bytes, range.FirstLength + 1);
        return Encoding.Latin1.GetBytes(PdfFixture.Append(Encoding.Latin1.GetString(bytes), "/Root 1 0 R", Store(number + 3)));
    }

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
    /// Builds a detached XML signature of a file (its digest and the certificate; the value is not checked here).
    /// </summary>
    /// <param name="data">The file.</param>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The XML.</returns>
    private static byte[] Xades(byte[] data, X509Certificate2 certificate) => Xades(data, Convert.ToBase64String(certificate.RawData));

    /// <summary>
    /// Builds a detached XML signature of a file with any certificate text and an optional signing time.
    /// </summary>
    /// <param name="data">The file.</param>
    /// <param name="certificate">The Base64 text of the certificate, or <see langword="null"/> for none.</param>
    /// <param name="signingTime">The signing time of the qualifying properties, if any.</param>
    /// <returns>The XML.</returns>
    private static byte[] Xades(byte[] data, string? certificate, DateTimeOffset? signingTime = null) => Encoding.UTF8.GetBytes(
        "<ds:Signature xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\" xmlns:xades=\"http://uri.etsi.org/01903/v1.3.2#\"><ds:SignedInfo><ds:Reference URI=\"nakaz.txt\">"
        + $"<ds:DigestMethod Algorithm=\"{Sha256}\"/>"
        + $"<ds:DigestValue>{Convert.ToBase64String(SHA256.HashData(data))}</ds:DigestValue></ds:Reference></ds:SignedInfo>"
        + "<ds:SignatureValue>AA==</ds:SignatureValue>"
        + (certificate is null ? string.Empty : $"<ds:KeyInfo><ds:X509Data><ds:X509Certificate>{certificate}</ds:X509Certificate></ds:X509Data></ds:KeyInfo>")
        + (signingTime is { } time ? $"<ds:Object><xades:QualifyingProperties><xades:SignedProperties><xades:SignedSignatureProperties><xades:SigningTime>{time.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}</xades:SigningTime></xades:SignedSignatureProperties></xades:SignedProperties></xades:QualifyingProperties></ds:Object>" : string.Empty)
        + "</ds:Signature>");

    /// <summary>
    /// Builds an ASiC manifest of one data file.
    /// </summary>
    /// <param name="file">The data file it names.</param>
    /// <param name="algorithm">The XML name of the digest algorithm.</param>
    /// <param name="digest">The digest.</param>
    /// <param name="signature">The signature it belongs to, or <see langword="null"/> for none.</param>
    /// <returns>The XML.</returns>
    private static byte[] Manifest(string file, string algorithm, byte[] digest, string? signature = "META-INF/signature001.p7s") => Encoding.UTF8.GetBytes(
        "<asic:ASiCManifest xmlns:asic=\"http://uri.etsi.org/02918/v1.2.1#\" xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">"
        + (signature is null ? string.Empty : $"<asic:SigReference URI=\"{signature}\" MimeType=\"application/pkcs7-signature\"/>")
        + $"<asic:DataObjectReference URI=\"{file}\"><ds:DigestMethod Algorithm=\"{algorithm}\"/><ds:DigestValue>{Convert.ToBase64String(digest)}</ds:DigestValue></asic:DataObjectReference>"
        + "</asic:ASiCManifest>");

    /// <summary>
    /// A certificate of a time-stamping service of an authority (the extended key usage RFC 3161 asks for).
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <returns>The certificate with its private key.</returns>
    private static X509Certificate2 TimeStamping(TestAuthority authority) => authority.Issue(
        new X500DistinguishedName("CN=Служба позначок часу"),
        Now.AddYears(-1),
        Now.AddYears(1),
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.8") }, critical: true)]);

    /// <summary>
    /// Adds an RFC 3161 signature time-stamp to the signer of a CAdES signature of the document.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="service">The certificate of the time-stamping service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <param name="imprint">The bytes the stamp covers (the signature value when null).</param>
    /// <returns>The signature with the stamp.</returns>
    private static byte[] Stamp(byte[] signature, X509Certificate2 service, DateTimeOffset at, byte[]? imprint = null)
    {
        var cms = new SignedCms(new ContentInfo(Document), detached: true);
        cms.Decode(signature);
        var signer = cms.SignerInfos[0];
        signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", Token(imprint ?? signer.GetSignature(), service, at)));
        return cms.Encode();
    }

    /// <summary>
    /// An RFC 3161 time-stamp token of bytes (SHA-256), signed by a time-stamping service.
    /// </summary>
    /// <param name="data">The bytes it covers.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <returns>The token.</returns>
    private static byte[] Token(byte[] data, X509Certificate2 service, DateTimeOffset at)
    {
        var info = new Rfc3161TimestampTokenInfo(new Oid("1.2.3.4"), new Oid("2.16.840.1.101.3.4.2.1"), SHA256.HashData(data), Garbage, at);
        var token = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        var stamper = new CmsSigner(service) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        stamper.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificate(service)));
        token.ComputeSignature(stamper);
        return token.Encode();
    }

    /// <summary>
    /// The ESS signing-certificate-v2 attribute naming a certificate by its SHA-256 (RFC 5035).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The attribute's value.</returns>
    private static byte[] SigningCertificate(X509Certificate2 certificate)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(SHA256.HashData(certificate.RawData));
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// An ASiC-E container of the document whose manifest the signer signed.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="signature">The name of the signature file.</param>
    /// <returns>The container.</returns>
    private byte[] AsicE(byte[] manifest, string signature = "META-INF/signature001.p7s") => Asic(
        ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")),
        ("наказ.txt", Document),
        ("META-INF/ASiCManifest001.xml", manifest),
        (signature, Cades(manifest, _signer)));

    /// <summary>
    /// An ASiC-E container of data files whose manifest the signer signed.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="files">The data files (name and content).</param>
    /// <returns>The container.</returns>
    private byte[] Container(byte[] manifest, params (string Name, byte[] Content)[] files) => Asic(
        [
            ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")),
            .. files,
            ("META-INF/ASiCManifest001.xml", manifest),
            ("META-INF/signature001.p7s", Cades(manifest, _signer)),
        ]);

    /// <summary>
    /// The verifier with the test authority as the trust list and no library for the national algorithms.
    /// </summary>
    /// <returns>The verifier.</returns>
    private DocumentSignatureVerifier Verifier() => new(_authority.Trust, new NoNationalLibrary(), _pdf);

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
        public NationalSignatureState Describe() => throw new NotSupportedException();
    }
}
