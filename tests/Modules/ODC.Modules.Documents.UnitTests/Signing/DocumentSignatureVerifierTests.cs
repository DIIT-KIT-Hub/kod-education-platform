using System.Buffers.Binary;
using System.Formats.Asn1;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The server's verification of document signatures (review C1, H2, H3) with a test certification authority: the
/// signature value, the certificate (qualified, for signing, of a CA of the trust list, the signer's, in force), the
/// bytes it covers (the document, the PDF byte ranges, the ASiC data file), appended signatures keeping the earlier ones
/// and what the server cannot verify refused. XML signatures: <see cref="XadesSignatureTests"/>.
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
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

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
        _xml.Dispose();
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

    /// <summary>
    /// A person without an account: every number the author named must be in the certificate, and once they proved who they
    /// are, it must be the very certificate of the proof.
    /// </summary>
    /// <param name="taxNumber">The taxpayer number the author named.</param>
    /// <param name="edrpou">The code of the organization the author named.</param>
    /// <param name="sameCertificate">Whether the proof was made with this certificate (<see langword="null"/>: there was none yet).</param>
    /// <param name="accepted">Whether the signature is theirs.</param>
    [Theory]
    [InlineData("1234567899", null, null, true)]
    [InlineData("1234567899", null, true, true)]
    [InlineData("1234567899", null, false, false)]
    [InlineData("3000011113", null, null, false)]
    [InlineData("1234567899", "00032112", null, false)]
    [InlineData(null, "00032112", null, false)]
    [InlineData(null, null, null, false)]
    public void An_invited_person_signs_with_the_key_the_author_named_only(string? taxNumber, string? edrpou, bool? sameCertificate, bool accepted)
    {
        var evidence = Evidence(SignatureFormat.CAdES, Cades(Document, _signer), taxNumber: string.Empty);
        var own = Verifier().Verify(evidence with { Invited = new ExpectedSigner("1234567899", null) }).Value!.Certificate;
        var expected = sameCertificate is { } same ? new ExpectedSigner(taxNumber, edrpou, own.IssuerName, same ? own.SerialNumber : "00") : new ExpectedSigner(taxNumber, edrpou);

        Assert.Equal(accepted ? null : "certificate_other_person", Code(Verifier().Verify(evidence with { Invited = expected })));
    }

    [Fact]
    public void An_rsa_signature_is_verified_too()
    {
        using var rsa = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), rsa: true);

        Assert.Equal(SignatureCheck.Server, Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, rsa))).Value!.Check);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_ecdsa_or_rsa_signature_suits_a_route_for_recipients_in_the_EU(bool rsa)
    {
        using var signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), rsa: rsa);

        Assert.Null(Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, signer)) with { International = true })));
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
    public void A_signature_file_is_the_signature_and_nothing_after_it()
    {
        // Security test S9-01: the decoder read the first object and ignored the rest, so the same signature with bytes
        // behind it was another file to every digest, and a place for bytes nobody signed.
        var signature = Cades(Document, _signer);
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, signature)).IsSuccess);

        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, [.. signature, 0x00]))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, [.. signature, .. "\r\nдодано"u8]))));
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, [.. signature, .. signature]))));
    }

    [Fact]
    public void The_certificate_must_be_the_signers_qualified_signing_certificate_in_force()
    {
        using var other = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович", "3000011113"), Now.AddYears(-1), Now.AddYears(1));
        using var encryption = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), usage: X509KeyUsageFlags.DataEncipherment);
        using var unqualified = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), qualified: false);
        using var future = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddDays(1), Now.AddYears(1));

        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, other)))));
        Assert.Equal("certificate_usage", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, encryption)))));
        Assert.Equal("certificate_not_qualified", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, unqualified)))));
        Assert.Equal("certificate_expired", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, future)))));
    }

    [Fact]
    public void The_certificate_must_carry_the_taxpayer_number_of_the_account()
    {
        using var namesake = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", "3000011113"), Now.AddYears(-1), Now.AddYears(1));
        using var without = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович", taxNumber: null), Now.AddYears(-1), Now.AddYears(1));
        using var renamed = _authority.Issue(TestAuthority.Person("Коваленко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));

        // A namesake's certificate carries another number, and one without a number cannot be tied to the account: the
        // name alone never decides (review C1).
        var other = Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, namesake)));
        var none = Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, without)));
        Assert.Equal("certificate_other_person", Code(other));
        Assert.Contains("не збігається", other.Error!.Message, StringComparison.Ordinal);
        Assert.Equal("certificate_other_person", Code(none));
        Assert.Contains("немає РНОКПП", none.Error!.Message, StringComparison.Ordinal);
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer))).IsSuccess);
        Assert.Equal("certificate_other_person", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer), taxNumber: "3000011113"))));

        // The number identifies the owner even when the name in the certificate is another one (a changed surname).
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, renamed))).IsSuccess);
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
        Assert.Equal(_signer.SerialNumber, verified.Value.Certificate.SerialNumber);

        // A file without the earlier signature, or with two new ones, is not the previous version plus one signature.
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer), previous))));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, _signer, previous: appended), previous))));
    }

    [Fact]
    public void An_appended_signature_keeps_every_earlier_signer_whole_with_the_certificates()
    {
        // Review H2: the earlier signer's unsigned attributes (here its signature time-stamp) are no part of its value.
        using var service = TimeStamping(_authority);
        using var first = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        using var carried = _authority.Issue(TestAuthority.Person("Коваленко", "Петро Іванович", "3000011113"), Now.AddYears(-1), Now.AddYears(1));
        var previous = Changed(Stamp(Cades(Document, first), service, Now.AddMinutes(-30)), cms => cms.AddCertificate(carried));
        var appended = Cades(Document, _signer, previous: previous);

        var verified = Verifier().Verify(Evidence(SignatureFormat.CAdES, appended, previous));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(_signer.SerialNumber, verified.Value.Certificate.SerialNumber);

        // The earlier signer's time-stamp taken away or replaced by another, a certificate of the previous version gone.
        var unstamped = Changed(appended, cms => SignerOf(cms, first).RemoveUnsignedAttribute(SignerOf(cms, first).UnsignedAttributes[0].Values[0]));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, unstamped, previous))));
        var restamped = Changed(unstamped, cms => SignerOf(cms, first).AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", Token(SignerOf(cms, first).GetSignature(), service, Now.AddMinutes(-20)))));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, restamped, previous))));
        var uncarried = Changed(appended, cms => cms.RemoveCertificate(carried));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, uncarried, previous))));

        // In an ASiC container the earlier signature file is compared the same way.
        (string, byte[])[] data = [("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document)];
        var stamped = Stamp(Cades(Document, first), service, Now.AddMinutes(-30));
        var grown = Cades(Document, _signer, previous: stamped);
        var container = Asic([.. data, ("META-INF/signature.p7s", stamped)]);
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.AsicS, Asic([.. data, ("META-INF/signature.p7s", grown)]), container)).IsSuccess);
        var bare = Changed(grown, cms => SignerOf(cms, first).RemoveUnsignedAttribute(SignerOf(cms, first).UnsignedAttributes[0].Values[0]));
        Assert.Equal("signature_chain", Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, Asic([.. data, ("META-INF/signature.p7s", bare)]), container))));
    }

    [Fact]
    public void A_manifest_beyond_the_xml_limits_is_refused_as_too_complex()
    {
        var deep = Encoding.UTF8.GetString(Manifest("наказ.txt", Sha256, SHA256.HashData(Document)))
            .Replace("</asic:ASiCManifest>", string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100)) + "</asic:ASiCManifest>", StringComparison.Ordinal);

        var refused = Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Encoding.UTF8.GetBytes(deep))));

        Assert.Equal("signature_unreadable", Code(refused));
        Assert.Contains("надто складний", refused.Error!.Message, StringComparison.Ordinal);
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
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);

        // A changed byte at the end (the closing %%EOF turned into %%XOF: a file a viewer reads no further than its
        // last %%EOF, refused as unreadable since review R6-V01), a PDF of another document.
        var tampered = (byte[])signed.Clone();
        Assert.Equal((byte)'O', tampered[^3]);
        tampered[^3] = (byte)'X';
        Assert.Equal("signature_unreadable", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, tampered, document: pdf))));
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
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);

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
        Assert.Contains("прочитати структуру PDF", unreadable.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_busy_with_other_pdfs_asks_to_try_again()
    {
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var gate = new SemaphoreSlim(1, 1);
        using var inspection = new PdfInspection(PdfLimits.Default with { QueueWait = TimeSpan.Zero }, gate);
        gate.Wait(TestContext.Current.CancellationToken);

        var busy = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), inspection, _xml).Verify(Evidence(SignatureFormat.PAdES, Pdf(pdf, _signer), document: pdf));
        Assert.Equal(DocumentSignatureVerifier.BusyCode, Code(busy));
        Assert.Equal(ErrorType.Unavailable, busy.Error!.Type);
    }

    [Fact]
    public void An_asic_container_holds_the_document_unchanged()
    {
        var container = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signature.p7s", Cades(Document, _signer)));
        var verified = Verifier().Verify(Evidence(SignatureFormat.AsicS, container));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);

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
    public void An_asic_e_signature_signs_a_manifest_whose_digest_of_the_document_is_checked()
    {
        var verified = Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("наказ.txt", Sha256, SHA256.HashData(Document)))));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);

        // A digest of other bytes, a manifest of another file.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("наказ.txt", Sha256, SHA256.HashData(Encoding.UTF8.GetBytes("Інше"))))))));
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(Manifest("інше.txt", Sha256, SHA256.HashData(Document)))))));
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
        Assert.Equal(SignatureCheck.Server, verified.Value.Check);

        // A file left out, one too many, another content.
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document, annex, annex))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, container, Document, other))));

        // A manifest that leaves a file out or names other bytes, an ASiC-S container.
        var partial = ManifestOf(("наказ.txt", Document));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Container(partial, ("наказ.txt", Document), ("додаток.txt", annex)), Document, annex))));
        var wrong = ManifestOf(("наказ.txt", Document), ("додаток.txt", other));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Container(wrong, ("наказ.txt", Document), ("додаток.txt", annex)), Document, annex))));
        Assert.Equal("signature_container", Code(Verifier().Verify(Several(SignatureFormat.AsicS, container, Document, annex))));
    }

    [Fact]
    public void A_manifest_names_its_files_as_the_library_escapes_them_r3_d01()
    {
        // Review R3-D01: the provider's library writes a name percent-encoded in the manifest (a Cyrillic letter, a space,
        // a plus sign) and as it is in the container; the names were compared letter for letter and the container refused.
        const string Name = "Наказ №5 про відпустку.txt";
        var manifest = Manifest(Uri.EscapeDataString(Name), Sha256, SHA256.HashData(Document));
        var one = Asic((Name, Document), ("META-INF/ASiCManifest001.xml", manifest), ("META-INF/signature001.p7s", Cades(manifest, _signer)));

        Assert.Null(Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, one))));

        var other = Encoding.UTF8.GetBytes("Додаток");
        var both = ManifestOf((Uri.EscapeDataString(Name), Document), (Uri.EscapeDataString("додаток 1+2.txt"), other));
        var two = Asic((Name, Document), ("додаток 1+2.txt", other), ("META-INF/ASiCManifest001.xml", both), ("META-INF/signature001.p7s", Cades(both, _signer)));

        Assert.Null(Code(Verifier().Verify(Several(SignatureFormat.AsicE, two, Document, other))));

        // A name with a percent sign of its own, written as it is or escaped.
        foreach (var uri in new[] { "100%.txt", "100%25.txt" })
        {
            var percent = Manifest(uri, Sha256, SHA256.HashData(Document));
            var container = Asic(("100%.txt", Document), ("META-INF/ASiCManifest001.xml", percent), ("META-INF/signature001.p7s", Cades(percent, _signer)));
            Assert.Null(Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, container))));
        }
    }

    [Fact]
    public void An_escaped_name_of_a_manifest_stands_for_one_entry_and_signs_nothing_else_r3_d01()
    {
        const string Name = "Наказ №5 про відпустку.txt";
        var escaped = Uri.EscapeDataString(Name);
        var other = Encoding.UTF8.GetBytes("Додаток");
        byte[] Holding(byte[] manifest, params (string, byte[])[] data)
            => Asic([.. data, ("META-INF/ASiCManifest001.xml", manifest), ("META-INF/signature001.p7s", Cades(manifest, _signer))]);
        string? Refusal(byte[] manifest) => Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Holding(manifest, (Name, Document)))));

        // The digest of other bytes under the escaped name, an escaped name of no entry, one entry named twice: as it is
        // and escaped.
        Assert.Equal("signature_document_mismatch", Refusal(Manifest(escaped, Sha256, SHA256.HashData(other))));
        Assert.Equal("signature_container", Refusal(Manifest(Uri.EscapeDataString("Інше.txt"), Sha256, SHA256.HashData(Document))));
        Assert.Equal("signature_container", Refusal(ManifestOf((Name, Document), (escaped, Document))));
        Assert.Equal("signature_container", Refusal(ManifestOf((escaped, Document), (escaped, Document))));

        // An entry whose own name is the escaped form, beside the entry that form stands for, is named by nothing: nobody
        // signed it.
        var beside = Holding(Manifest(escaped, Sha256, SHA256.HashData(Document)), (Name, Document), (escaped, other));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, beside, Document, other))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, beside))));

        // Where a container holds both, each has one name in the manifest, and its digest is that entry's.
        (string, byte[])[] pair = [("a b.txt", Document), ("a%20b.txt", other)];
        Assert.Null(Code(Verifier().Verify(Several(SignatureFormat.AsicE, Holding(ManifestOf(("a%20b.txt", Document), ("a%2520b.txt", other)), pair), Document, other))));
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Holding(ManifestOf(("a%20b.txt", other), ("a%2520b.txt", Document)), pair), Document, other))));
        Assert.Equal("signature_container", Code(Verifier().Verify(Several(SignatureFormat.AsicE, Holding(ManifestOf(("a b.txt", Document), ("a%20b.txt", Document)), pair), Document, other))));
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
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, AsicE(manifest, "META-INF/signature002.p7s")))));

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
        Assert.Equal("Шевченко Тарас Григорович", verified.Value.Certificate.SubjectFullName);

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
    public void A_time_stamp_of_a_trusted_authority_is_the_signing_time()
    {
        using var service = TimeStamping(_authority);

        var verified = Verifier().Verify(Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), service, Now.AddMinutes(-30))));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal(Now.AddMinutes(-30).ToUnixTimeSeconds(), verified.Value.SignedAt.ToUnixTimeSeconds());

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

    [Fact]
    public void A_listed_time_stamping_service_is_recognised_however_its_usage_is_written()
    {
        // Review R3-C01: the certificates of accredited services name a second usage or leave the extension uncritical.
        using var service = TimeStamps.Service(_authority, Now, critical: false, TimeStamps.TimeStamping, TimeStamps.OcspSigning);
        using var several = TimeStamps.Service(_authority, Now, critical: true, TimeStamps.OcspSigning, TimeStamps.TimeStamping);
        using var none = TimeStamps.Service(_authority, Now, critical: true, TimeStamps.OcspSigning);
        var listing = new DocumentSignatureVerifier(_authority.TrustListing(service, none), new NoNationalLibrary(), _pdf, _xml);
        SignatureEvidence Stamped(X509Certificate2 by, byte[]? imprint = null) => Evidence(SignatureFormat.CAdES, Stamp(Cades(Document, _signer), by, Now.AddMinutes(-5), imprint)) with { Level = "T" };

        var verified = listing.Verify(Stamped(service));
        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal("T", verified.Value.Level);
        Assert.Equal(Now.AddMinutes(-5).ToUnixTimeSeconds(), verified.Value.SignedAt.ToUnixTimeSeconds());
        Assert.True(Verifier().Verify(Stamped(several)).IsSuccess);

        // The list does not hold it, or it is not for time-stamps: signing again changes nothing, and the refusal says so.
        foreach (var refused in new[] { Verifier().Verify(Stamped(service)), listing.Verify(Stamped(none)) })
        {
            Assert.Equal("signature_level", Code(refused));
            Assert.Contains("службу позначок часу надавача не визнано", refused.Error!.Message, StringComparison.Ordinal);
        }

        // A stamp of other bytes is broken: signing again may help.
        var broken = listing.Verify(Stamped(service, Garbage));
        Assert.Equal("signature_level", Code(broken));
        Assert.Contains("Підпишіть ще раз", broken.Error!.Message, StringComparison.Ordinal);

        // A document time-stamp of a PDF is judged the same way.
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var archived = LongTerm(Pdf(pdf, _signer), 4, service);
        Assert.Null(Code(listing.Verify(Evidence(SignatureFormat.PAdES, archived, document: pdf))));
        Assert.Equal("signature_timestamp_untrusted", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, archived, document: pdf))));
    }

    [Fact]
    public void A_time_stamp_without_the_certificate_of_its_service_is_found_in_the_trust_list_r3_d02()
    {
        // Review R3-D02: the provider's library does not ask the service for its certificate, so by RFC 3161 the token
        // carries none; the trust list holds it.
        using var service = TimeStamps.Service(_authority, Now);
        var listing = new DocumentSignatureVerifier(_authority.TrustListing(service), new NoNationalLibrary(), _pdf, _xml);
        var signed = new SignedCms(new ContentInfo(Document), detached: true);
        signed.Decode(Cades(Document, _signer));
        var signer = signed.SignerInfos[0];
        var token = new SignedCms();
        token.Decode(Token(signer.GetSignature(), service, Now.AddMinutes(-5)));
        token.RemoveCertificate(token.Certificates[0]);
        signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", token.Encode()));

        var verified = listing.Verify(Evidence(SignatureFormat.CAdES, signed.Encode()) with { Level = "T" });

        Assert.True(verified.IsSuccess, verified.Error?.Message);
        Assert.Equal("T", verified.Value.Level);
        Assert.Equal(Now.AddMinutes(-5).ToUnixTimeSeconds(), verified.Value.SignedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void A_time_stamp_without_a_certificate_is_judged_like_one_that_carries_it_r3_d02()
    {
        using var service = TimeStamps.Service(_authority, Now, critical: false);
        using var none = TimeStamps.Service(_authority, Now, critical: true, TimeStamps.OcspSigning);
        var listing = new DocumentSignatureVerifier(_authority.TrustListing(service, none), new NoNationalLibrary(), _pdf, _xml);
        SignatureEvidence Stamped(X509Certificate2 by, byte[]? imprint = null) => Evidence(
            SignatureFormat.CAdES,
            Changed(Cades(Document, _signer), cms =>
            {
                var signer = cms.SignerInfos[0];
                signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", TimeStamps.WithoutCertificates(Token(imprint ?? signer.GetSignature(), by, Now.AddMinutes(-5)))));
            })) with { Level = "T" };

        Assert.True(listing.Verify(Stamped(service)).IsSuccess);

        // A service the list does not hold, or a listed certificate that is not for time-stamps: nobody's stamp, and
        // signing again changes nothing.
        foreach (var refused in new[] { Verifier().Verify(Stamped(service)), listing.Verify(Stamped(none)) })
        {
            Assert.Equal("signature_level", Code(refused));
            Assert.Contains("службу позначок часу надавача не визнано", refused.Error!.Message, StringComparison.Ordinal);
        }

        // Without a level asked, such a stamp is left out and the time is the one the signature names.
        var leftOut = Verifier().Verify(Stamped(service) with { Level = null });
        Assert.True(leftOut.IsSuccess, leftOut.Error?.Message);
        Assert.Equal(Now.AddMinutes(-1).ToUnixTimeSeconds(), leftOut.Value.SignedAt.ToUnixTimeSeconds());

        // A stamp of other bytes is broken, whoever signed it.
        var broken = listing.Verify(Stamped(service, Garbage));
        Assert.Equal("signature_level", Code(broken));
        Assert.Contains("Підпишіть ще раз", broken.Error!.Message, StringComparison.Ordinal);

        // A document time-stamp of a PDF is found in the list the same way.
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var archived = LongTerm(Pdf(pdf, _signer), 4, service, token: covered => TimeStamps.WithoutCertificates(Token(covered, service, Now.AddMinutes(-1))));
        Assert.Null(Code(listing.Verify(Evidence(SignatureFormat.PAdES, archived, document: pdf))));
        Assert.Equal("signature_timestamp_untrusted", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, archived, document: pdf))));
        var elsewhere = LongTerm(Pdf(pdf, _signer), 4, service, token: _ => TimeStamps.WithoutCertificates(Token(Garbage, service, Now.AddMinutes(-1))));
        Assert.Equal("signature_timestamp", Code(listing.Verify(Evidence(SignatureFormat.PAdES, elsewhere, document: pdf))));
    }

    [Fact]
    public void A_national_digest_of_the_certificate_is_compared_by_the_library()
    {
        // Review R3-C03: with an ECDSA key nobody compared it, so the attribute could name any certificate.
        const string Gost = "1.2.804.2.1.1.1.1.2.1";
        byte[] Naming(byte[] digest, string algorithm)
        {
            var signer = new CmsSigner(_signer) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
            signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", TimeStamps.SigningCertificate(digest, algorithm)));
            signer.SignedAttributes.Add(new Pkcs9SigningTime(Now.UtcDateTime));
            var cms = new SignedCms(new ContentInfo(Document), detached: true);
            cms.ComputeSignature(signer);
            return cms.Encode();
        }

        // The library's answer is scripted: a digest of the certificate tells one certificate from another.
        var library = new NoNationalLibrary { Hash = static (algorithm, data) => SHA256.HashData([.. Encoding.ASCII.GetBytes(algorithm), .. data]) };
        var verifier = new DocumentSignatureVerifier(_authority.Trust, library, _pdf, _xml);
        var right = library.Hash(Gost, _signer.RawData)!;
        var other = library.Hash(Gost, _authority.Root.RawData)!;

        Assert.Null(Code(verifier.Verify(Evidence(SignatureFormat.CAdES, Naming(right, Gost)))));
        Assert.Equal("HashAsync", Assert.Single(library.Calls));
        Assert.Equal("signature_invalid", Code(verifier.Verify(Evidence(SignatureFormat.CAdES, Naming(other, Gost)))));

        // Without the library nobody can tell; an unknown national algorithm is refused without asking it.
        Assert.Equal("signature_unverifiable", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Naming(right, Gost)))));
        library.Calls.Clear();
        Assert.Equal("signature_algorithm", Code(verifier.Verify(Evidence(SignatureFormat.CAdES, Naming(right, "1.2.804.2.1.1.1.1.2.9")))));
        Assert.Empty(library.Calls);

        // Abroad nobody could compare it, so a route for recipients in the EU refuses it although the key is ECDSA.
        Assert.Equal("signature_algorithm_international", Code(verifier.Verify(Evidence(SignatureFormat.CAdES, Naming(right, Gost)) with { International = true })));
        Assert.Empty(library.Calls);
    }

    [Fact]
    public void The_level_is_the_one_the_signature_really_has()
    {
        // Audit SIG-02: the level came from the request, so a bare signature was kept as one with a time-stamp and the
        // validation data.
        using var service = TimeStamping(_authority);
        var bare = Cades(Document, _signer);
        var stamped = Stamp(bare, service, Now.AddMinutes(-5));
        var good = StatusFixture.Basic(_authority, _authority.Root, _signer, Now);
        var complete = WithData(stamped, good);

        Assert.Equal("BES", Verifier().Verify(Evidence(SignatureFormat.CAdES, bare)).Value!.Level);
        Assert.Equal("T", Verifier().Verify(Evidence(SignatureFormat.CAdES, stamped)).Value!.Level);
        Assert.Equal("C", Verifier().Verify(Evidence(SignatureFormat.CAdES, WithData(stamped, null))).Value!.Level);
        Assert.Equal("XL", Verifier().Verify(Evidence(SignatureFormat.CAdES, complete)).Value!.Level);

        // Validation data without a trusted time-stamp, of another certificate or of a revoked one make no higher level.
        Assert.Equal("BES", Verifier().Verify(Evidence(SignatureFormat.CAdES, WithData(bare, good))).Value!.Level);
        using var other = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        Assert.Equal("C", Verifier().Verify(Evidence(SignatureFormat.CAdES, WithData(stamped, StatusFixture.Basic(_authority, _authority.Root, other, Now)))).Value!.Level);
        Assert.Equal("C", Verifier().Verify(Evidence(SignatureFormat.CAdES, WithData(stamped, StatusFixture.Basic(_authority, _authority.Root, _signer, Now, revoked: true)))).Value!.Level);
    }

    [Fact]
    public void A_signature_below_the_level_of_the_route_is_refused()
    {
        using var service = TimeStamping(_authority);
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamping(stranger);
        var bare = Cades(Document, _signer);
        Result<VerifiedSignature> At(string level, byte[] signature) => Verifier().Verify(Evidence(SignatureFormat.CAdES, signature) with { Level = level });

        Assert.True(At("BES", bare).IsSuccess);
        var refused = At("T", bare);
        Assert.Equal("signature_level", Code(refused));
        Assert.Contains("BES", refused.Error!.Message, StringComparison.Ordinal);
        Assert.True(At("T", Stamp(bare, service, Now.AddMinutes(-5))).IsSuccess);
        Assert.Equal("signature_level", Code(At("XL-CSK", Stamp(bare, service, Now.AddMinutes(-5)))));

        // A time-stamp of an authority nobody trusts, or of other bytes, is none.
        Assert.Equal("signature_level", Code(At("T", Stamp(bare, foreign, Now.AddMinutes(-5)))));
        Assert.Equal("signature_level", Code(At("T", Stamp(bare, service, Now.AddMinutes(-5), imprint: Garbage))));
    }

    [Fact]
    public void The_level_of_a_pdf_follows_its_time_stamp_and_its_security_store()
    {
        var pdf = Encoding.Latin1.GetBytes(PdfBasis);
        var signed = Pdf(pdf, _signer);

        // Without a signature time-stamp a security store and a document time-stamp make no long-term signature.
        using var service = TimeStamping(_authority);
        Assert.Equal("B-B", Verifier().Verify(Evidence(SignatureFormat.PAdES, signed, document: pdf)).Value!.Level);
        Assert.Equal("B-B", Verifier().Verify(Evidence(SignatureFormat.PAdES, LongTerm(signed, 4, service), document: pdf)).Value!.Level);
        Assert.Equal("signature_level", Code(Verifier().Verify(Evidence(SignatureFormat.PAdES, signed, document: pdf) with { Level = "B-LT" })));

        var stamped = Pdf(pdf, _signer, service: service);
        Assert.Equal("B-T", Verifier().Verify(Evidence(SignatureFormat.PAdES, stamped, document: pdf)).Value!.Level);

        // The store holds the answer about the signer, then a document time-stamp of a trusted authority too.
        var answer = Encoding.Latin1.GetString(StatusFixture.Basic(_authority, _authority.Root, _signer, Now));
        var stored = LongTerm(stamped, 4, service, answer: answer);
        Assert.Equal("B-LTA", Verifier().Verify(Evidence(SignatureFormat.PAdES, stored, document: pdf)).Value!.Level);
        var validated = Encoding.Latin1.GetBytes(PdfFixture.Append(
            Encoding.Latin1.GetString(stamped),
            "/Root 1 0 R",
            [(1, "<< /Type /Catalog /Pages 2 0 R /DSS 4 0 R >>"), (4, "<< /Type /DSS /OCSPs [5 0 R] >>"), (5, $"<< /Length {answer.Length} >> stream\n{answer}\nendstream")]));
        Assert.Equal("B-LT", Verifier().Verify(Evidence(SignatureFormat.PAdES, validated, document: pdf)).Value!.Level);
    }

    [Fact]
    public void An_authority_the_trust_list_does_not_hold_byte_for_byte_is_never_carried()
    {
        // Audit SIG-04: a forged authority of the same name and key identifier travels in the signature and vouches for a
        // certificate of the forger's making; the provider's library takes the certificates a container carries.
        using var impostor = _authority.Impostor();
        using var forged = impostor.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        Assert.Equal(_authority.Root.SubjectName.Name, impostor.Root.SubjectName.Name);
        var library = new NoNationalLibrary();
        var verifier = new DocumentSignatureVerifier(_authority.Trust, library, _pdf, _xml);
        byte[] Carrying(byte[] signature) => Changed(signature, cms => cms.AddCertificate(impostor.Root));
        byte[] Valued(byte[] signature) => WithData(signature, null, impostor.Root);
        string? Cms(byte[] signature) => Code(verifier.Verify(Evidence(SignatureFormat.CAdES, signature)));

        // Signed by a certificate of the impostor, then by the genuine signer: the carried authority alone refuses it.
        foreach (var signer in new[] { forged, _signer })
        {
            var bare = Cades(Document, signer);
            Assert.Equal("certificate_untrusted", Cms(Carrying(bare)));
            Assert.Equal("certificate_untrusted", Cms(Valued(bare)));
            var container = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signature.p7s", Valued(bare)));
            Assert.Equal("certificate_untrusted", Code(verifier.Verify(Evidence(SignatureFormat.AsicS, container))));

            var manifest = Manifest("наказ.txt", Sha256, SHA256.HashData(Document));
            var asicE = Asic(
                ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")),
                ("наказ.txt", Document),
                ("META-INF/ASiCManifest001.xml", manifest),
                ("META-INF/signature001.p7s", Changed(Cades(manifest, signer), cms => cms.AddCertificate(impostor.Root), manifest)));
            Assert.Equal("certificate_untrusted", Code(verifier.Verify(Evidence(SignatureFormat.AsicE, asicE))));
        }

        // The certificate of the impostor alone, naming the listed authority; and a time-stamp that carries the impostor.
        Assert.Equal("certificate_untrusted", Cms(Cades(Document, forged)));
        using var service = TimeStamping(_authority);
        var stamp = new SignedCms();
        stamp.Decode(Token([1], service, Now));
        stamp.AddCertificate(impostor.Root);
        Assert.Equal("certificate_untrusted", Cms(Changed(Cades(Document, _signer), cms => cms.SignerInfos[0].AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", stamp.Encode())))));
        Assert.Empty(library.Calls);

        // The listed authority itself may travel along.
        Assert.Null(Cms(Changed(Cades(Document, _signer), cms => cms.AddCertificate(_authority.Root))));
        Assert.Null(Cms(WithData(Cades(Document, _signer), null)));
    }

    [Fact]
    public void The_signed_attributes_name_the_certificate_that_signed()
    {
        // Audit SIG-06: without the signing-certificate attribute a certificate of the same key can take another's place.
        static byte[] Sign(CmsSigner signer)
        {
            var cms = new SignedCms(new ContentInfo(Document), detached: true);
            cms.ComputeSignature(signer);
            return cms.Encode();
        }

        using var other = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        var bare = new CmsSigner(_signer) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        bare.SignedAttributes.Add(new Pkcs9SigningTime(Now.UtcDateTime));
        var plain = new CmsSigner(_signer) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };

        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Sign(bare)))));
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Sign(plain)))));
        Assert.Equal("signature_invalid", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Sign(SignatureChecks.Signer(_signer, Now, named: other))))));
        Assert.True(Verifier().Verify(Evidence(SignatureFormat.CAdES, Sign(SignatureChecks.Signer(_signer, Now)))).IsSuccess);
    }

    [Fact]
    public void A_container_holds_only_what_the_cabinets_containers_hold()
    {
        // Audit SIG-07: what the signature does not cover stands beside it under a name another program opens.
        var signature = Cades(Document, _signer);
        string? Refusal(params (string, byte[])[] more)
            => Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, Asic([("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signature.p7s", signature), .. more]))));

        Assert.Null(Refusal());
        foreach (var name in new[] { "META-INF/наказ.docx", "META-INF/signature.p7s.txt", "META-INF/container.xml", "meta-inf/signature.p7s", "META-INF/ASiCManifest.xml", "META-INF/timestamp.tst", "MIMETYPE", "../наказ.txt", "a\\b.txt", "C:наказ.txt" })
        {
            Assert.Equal("signature_container", Refusal((name, Garbage)));
        }

        // Another media type, a folder that holds bytes.
        var typed = Asic(("mimetype", Encoding.ASCII.GetBytes("application/vnd.openxmlformats")), ("наказ.txt", Document), ("META-INF/signature.p7s", signature));
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, typed))));
        Assert.Equal("signature_container", Refusal(("Додатки/", Garbage)));

        // A second manifest of the same signature.
        var manifest = Manifest("наказ.txt", Sha256, SHA256.HashData(Document));
        var twice = Asic(("наказ.txt", Document), ("META-INF/ASiCManifest001.xml", manifest), ("META-INF/ASiCManifest002.xml", manifest), ("META-INF/signature001.p7s", Cades(manifest, _signer)));
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, twice))));
    }

    [Fact]
    public void A_container_is_the_entries_its_directory_lists_and_nothing_else_r3_d03()
    {
        // Review R3-D03: the entries are read from the directory at the end of the file, so what stands elsewhere in it was seen
        // by no check, while a program that reads the file from its beginning shows it.
        (string, byte[])[] entries = [("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), ("наказ.txt", Document), ("META-INF/signature.p7s", Cades(Document, _signer))];
        var sound = Asic(entries);
        string? Refusal(byte[] container) => Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, container)));
        Assert.Null(Refusal(sound));

        // A whole entry the directory does not list.
        var other = Asic(("звільнення.txt", Garbage));
        Assert.Equal("signature_container", Refusal(BeforeDirectory(sound, other[..DirectoryOf(other)])));

        // Another name of the same length before the data than in the directory (the first one in the file is the header's).
        byte[] renamed = [.. sound];
        Encoding.UTF8.GetBytes("показ.txt").CopyTo(renamed, renamed.AsSpan().IndexOf(Encoding.UTF8.GetBytes("наказ.txt")));
        Assert.Equal("signature_container", Refusal(renamed));

        // A comment of the archive, bytes after its end, an empty folder.
        Assert.Equal("signature_container", Refusal([.. sound[..^2], 3, 0, .. Garbage]));
        Assert.Equal("signature_container", Refusal([.. sound, .. Garbage]));
        Assert.Equal("signature_container", Refusal(Asic([.. entries, ("Звільнити/", [])])));
    }

    [Fact]
    public void A_container_written_with_data_descriptors_is_nothing_but_its_entries_too_r3_d03()
    {
        // A program that writes the archive as a stream puts the checksum and the sizes after the data.
        var plain = Asic(("наказ.txt", Document));
        Assert.True(SafeZip.HoldsNothingElse(plain));
        foreach (var marked in new[] { true, false })
        {
            byte[] mark = marked ? [0x50, 0x4B, 0x07, 0x08] : [];
            var streamed = BeforeDirectory(plain, [.. mark, .. plain[14..26]]);
            streamed.AsSpan(14, 12).Clear();
            streamed[6] |= 0x08;
            streamed[DirectoryOf(streamed) + 8] |= 0x08;
            Assert.True(SafeZip.HoldsNothingElse(streamed));

            // Other values than the directory's, and bytes after them.
            byte[] changed = [.. streamed];
            changed[DirectoryOf(changed) - 1] ^= 0x01;
            Assert.False(SafeZip.HoldsNothingElse(changed));
            Assert.False(SafeZip.HoldsNothingElse(BeforeDirectory(streamed, Garbage)));
        }

        Assert.False(SafeZip.HoldsNothingElse(Garbage));
        Assert.False(SafeZip.HoldsNothingElse(BeforeDirectory(plain, Garbage)));
    }

    [Theory]
    [InlineData(0x7075, true)]
    [InlineData(0x7075, false)]
    [InlineData(0x6375, true)]
    public void A_container_whose_extra_field_names_another_file_is_refused_r3_e03(int kind, bool inDirectory)
    {
        var zip = Asic(("mimetype", "application/vnd.etsi.asic-s+zip"u8.ToArray()), ("META-INF/signature.p7s", Cades(Document, _signer)), ("order.txt", Document));
        Assert.Null(Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, zip))));

        // Info-ZIP Unicode Path (0x7075): unzip shows "cancelled.txt". Other blocks (here the time, 0x5455) change nothing.
        Assert.Null(Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, WithExtra(zip, "order.txt", [0x55, 0x54, 1, 0, 0], inDirectory)))));
        byte[] shown = [1, .. BitConverter.GetBytes(Crc32("order.txt"u8)), .. "cancelled.txt"u8];
        byte[] block = [0x55, 0x54, 1, 0, 0, (byte)kind, (byte)(kind >> 8), (byte)shown.Length, 0, .. shown];
        Assert.Equal("signature_container", Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, WithExtra(zip, "order.txt", block, inDirectory)))));
    }

    [Fact]
    public void An_asic_s_container_carries_nothing_its_signature_does_not_cover()
    {
        // Review R3-C02: a signature file without a signature stood in the container under a trusted name, signed by nobody.
        var signature = Cades(Document, _signer);
        var empty = Changed(signature, static cms => cms.RemoveSignature(0));
        string? Refusal(byte[] signed, params (string, byte[])[] more) => Code(Verifier().Verify(Evidence(SignatureFormat.AsicS, Asic([("наказ.txt", Document), ("META-INF/signature.p7s", signed), .. more]))));

        Assert.Null(Refusal(signature));
        Assert.Equal("signature_container", Refusal(signature, ("META-INF/signature2.p7s", empty)));
        Assert.Equal("signature_container", Refusal(signature, ("META-INF/signatures9.xml", XadesFixture.SignaturesFile())));
        Assert.Equal("signature_container", Refusal(signature, ("META-INF/signatures9.xml", Encoding.UTF8.GetBytes("<наказ>Звільнити</наказ>"))));
        Assert.Equal("signature_unreadable", Refusal(signature, ("META-INF/signatures9.xml", Garbage)));

        // Bytes after the signature. The file itself held inside it is what it signs.
        var trailing = Refusal([.. signature, .. Garbage]);
        Assert.True(trailing is "signature_container" or "signature_unreadable", trailing);
        Assert.Null(Refusal(Cades(Document, _signer, detached: false)));
    }

    [Fact]
    public void An_asic_e_container_carries_nothing_its_signatures_do_not_cover()
    {
        // Review R3-C02.
        var digest = SHA256.HashData(Document);
        var manifest = Manifest("наказ.txt", Sha256, digest);
        var signature = Cades(manifest, _signer);
        var empty = Changed(signature, static cms => cms.RemoveSignature(0), manifest);
        string? Refusal(byte[] own, byte[] signed, params (string, byte[])[] more)
            => Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic([("наказ.txt", Document), ("META-INF/ASiCManifest001.xml", own), ("META-INF/signature001.p7s", signed), .. more]))));

        Assert.Null(Refusal(manifest, signature));
        Assert.Equal("signature_container", Refusal(manifest, signature, ("META-INF/signature2.p7s", empty)));
        Assert.Equal("signature_container", Refusal(manifest, signature, ("META-INF/signature2.p7s", empty), ("META-INF/ASiCManifest002.xml", Manifest("наказ.txt", Sha256, digest, "META-INF/signature2.p7s"))));
        Assert.Equal("signature_container", Refusal(manifest, signature, ("META-INF/signatures9.xml", XadesFixture.SignaturesFile())));

        // A manifest of a signature that is not there, of no CAdES signature, one that cannot be read whole.
        Assert.Equal("signature_container", Refusal(manifest, signature, ("META-INF/ASiCManifest002.xml", Manifest("наказ.txt", Sha256, digest, "META-INF/signature002.p7s"))));
        Assert.Equal("signature_container", Refusal(manifest, signature, ("META-INF/ASiCManifest002.xml", Manifest("наказ.txt", Sha256, digest, "наказ.txt"))));
        Assert.Equal("signature_unreadable", Refusal(manifest, signature, ("META-INF/ASiCManifest002.xml", Encoding.UTF8.GetBytes("<текст>Звільнити</текст>"))));

        // The signed manifest itself: a file named twice, one without its digest, the digest of another entry wrong.
        var text = Encoding.UTF8.GetString(manifest);
        static string Reference(string uri, byte[]? value) => $"<asic:DataObjectReference URI=\"{uri}\"><ds:DigestMethod Algorithm=\"{Sha256}\"/>{(value is null ? string.Empty : $"<ds:DigestValue>{Convert.ToBase64String(value)}</ds:DigestValue>")}</asic:DataObjectReference></asic:ASiCManifest>";
        string? With(string reference)
        {
            var other = Encoding.UTF8.GetBytes(text.Replace("</asic:ASiCManifest>", reference, StringComparison.Ordinal));
            return Refusal(other, Cades(other, _signer), ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")));
        }

        Assert.Null(With(Reference("mimetype", SHA256.HashData(Encoding.ASCII.GetBytes("application/vnd.etsi.asic-e+zip")))));
        Assert.Equal("signature_container", With(Reference("mimetype", digest)));
        Assert.Equal("signature_container", With(Reference("наказ.txt", digest)));
        Assert.Equal("signature_unreadable", With(Reference("mimetype", null)));

        // The manifest held inside its signature is what it signs; another content in the signature is not.
        Assert.Null(Refusal(manifest, Cades(manifest, _signer, detached: false)));
        Assert.Equal("signature_container", Refusal(manifest, Cades(Document, _signer, detached: false)));
    }

    [Fact]
    public void The_manifest_of_the_package_gives_media_types_and_nothing_else()
    {
        // Review R3-C02: the provider's library writes it beside a XAdES signature, and no signature covers it.
        static string Entry(string path, string type, string more = "") => $"<manifest:file-entry manifest:full-path=\"{path}\" manifest:media-type=\"{type}\"{more}/>";
        static byte[] Package(string inside, string more = "") => Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"{more}>{inside}</manifest:manifest>");
        const string Type = "application/vnd.etsi.asic-e+zip";
        var signatures = XadesFixture.SignaturesFile(XadesFixture.Signature(_signer, [("наказ.txt", Document)]));
        var manifest = Manifest("наказ.txt", Sha256, SHA256.HashData(Document));
        string? Xades(byte[] package) => Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(("mimetype", Encoding.ASCII.GetBytes(Type)), ("наказ.txt", Document), ("META-INF/manifest.xml", package), ("META-INF/signatures001.xml", signatures)))));
        string? Cms(byte[] package) => Code(Verifier().Verify(Evidence(SignatureFormat.AsicE, Asic(("наказ.txt", Document), ("META-INF/manifest.xml", package), ("META-INF/ASiCManifest001.xml", manifest), ("META-INF/signature001.p7s", Cades(manifest, _signer))))));

        var whole = Entry("/", Type) + "\n\t" + Entry("наказ.txt", "application/octet-stream") + "\r\n";
        foreach (var sound in new[] { Package(whole), Package(whole, " manifest:version=\"1.2\""), Package(Entry("наказ.txt", "text/plain")) })
        {
            Assert.Null(Xades(sound));
            Assert.Null(Cms(sound));
        }

        byte[][] unsound =
        [
            Garbage,
            Encoding.UTF8.GetBytes("<наказ>Звільнити</наказ>"),
            Package(whole + "Звільнити"),
            Package(whole + "<![CDATA[ ]]>"),
            Package(whole + "<!-- Звільнити -->"),
            Package(whole + "<?note Звільнити?>"),
            [.. Package(whole), .. Encoding.UTF8.GetBytes("<!-- Звільнити -->")],
            Package(whole + "<note xmlns=\"\"/>"),
            Package(whole.Replace("/>", ">Звільнити</manifest:file-entry>", StringComparison.Ordinal)),
            Package(whole, " note=\"Звільнити\""),
            Package(whole, " xmlns:note=\"Звільнити\""),
            Package(whole, " manifest:version=\"Звільнити\""),
            Package(Entry("/", Type, " note=\"Звільнити\"")),
            Package(Entry("/", "application/pdf")),
            Package(Entry("наказ.txt", "Звільнити")),
            Package(Entry("інше.txt", "text/plain")),
            Package(Entry("META-INF/signatures001.xml", "text/xml")),
            Package(whole + Entry("наказ.txt", "text/plain")),
        ];
        foreach (var refused in unsound)
        {
            Assert.Equal("signature_container", Xades(refused));
            Assert.Equal("signature_container", Cms(refused));
        }
    }

    [Fact]
    public void A_weak_key_or_digest_is_refused()
    {
        // Audit SIG-08.
#pragma warning disable CA5385, S4426 // A weak key on purpose: it must be refused.
        using var small = RSA.Create(1024);
#pragma warning restore CA5385, S4426
        using var weak = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), weakKey: small);
        Assert.Equal("signature_algorithm", Code(Verifier().Verify(Evidence(SignatureFormat.CAdES, Cades(Document, weak)))));

        var signer = SignatureChecks.Signer(_signer, Now);
        signer.DigestAlgorithm = new Oid("1.3.14.3.2.26");
        var cms = new SignedCms(new ContentInfo(Document), detached: true);
        cms.ComputeSignature(signer);
        Assert.False(Verifier().Verify(Evidence(SignatureFormat.CAdES, cms.Encode())).IsSuccess);

        Assert.True(SignatureAlgorithms.IsKey(_signer));
        Assert.False(SignatureAlgorithms.IsKey(weak));
        Assert.True(SignatureAlgorithms.IsDigest("2.16.840.1.101.3.4.2.3"));
        Assert.False(SignatureAlgorithms.IsDigest("1.3.14.3.2.26"));
    }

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
    /// <param name="taxNumber">The taxpayer number on the signer's card (the test signer's by default).</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Evidence(SignatureFormat format, byte[] signed, byte[]? previous = null, byte[]? document = null, string taxNumber = "1234567899")
        => new(format, document ?? Document, signed, previous is null ? null : new ReadOnlyMemory<byte>?(previous), Now.AddDays(-1), Now.AddMinutes(10), Now, taxNumber);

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

        var signer = SignatureChecks.Signer(certificate, signingTime ?? Now.AddMinutes(-1));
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
    /// <param name="service">The certificate of the time-stamping service, or <see langword="null"/> for no signature time-stamp.</param>
    /// <returns>The signed PDF.</returns>
    private static byte[] Pdf(byte[] pdf, X509Certificate2 certificate, int number = 3, X509Certificate2? service = null)
    {
        // The update holds the signature dictionary and ends with its cross-reference, which lists it.
        var update = PdfFixture.Append(
            Encoding.Latin1.GetString(pdf),
            "/Root 1 0 R",
            [(number, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', 16384)}> >>")]);
        var (bytes, range) = PdfFixture.Sign(update);
        var signed = bytes.AsSpan(0, range.FirstLength).ToArray().Concat(bytes.AsSpan(range.SecondOffset).ToArray()).ToArray();
        var signature = Cades(signed, certificate);
        var hex = Convert.ToHexString(service is null ? signature : Stamp(signature, service, Now.AddMinutes(-1)));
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
    /// <param name="answer">The OCSP answer the store holds (as Latin-1 text), or <see langword="null"/> for a store of certificates.</param>
    /// <returns>The file.</returns>
    private static byte[] LongTerm(byte[] signed, int number, X509Certificate2 service, (int Number, string Body)[]? extra = null, Func<byte[], byte[]>? token = null, string? answer = null)
    {
        (int, string)[] Store(int at) =>
        [
            (1, $"<< /Type /Catalog /Pages 2 0 R /DSS {at} 0 R >>"),
            (at, answer is null ? $"<< /Type /DSS /Certs [{at + 1} 0 R] >>" : $"<< /Type /DSS /OCSPs [{at + 1} 0 R] >>"),
            (at + 1, $"<< /Length {(answer ?? "CERT").Length} >> stream\n{answer ?? "CERT"}\nendstream"),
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
    /// Where the central directory of a ZIP file without a comment begins, as its last record tells.
    /// </summary>
    /// <param name="zip">The file.</param>
    /// <returns>The offset.</returns>
    private static int DirectoryOf(byte[] zip) => BinaryPrimitives.ReadInt32LittleEndian(zip.AsSpan(zip.Length - 6));

    /// <summary>
    /// Puts bytes between the entries of a ZIP file and its directory, which goes on being found.
    /// </summary>
    /// <param name="zip">The file.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The new file.</returns>
    private static byte[] BeforeDirectory(byte[] zip, byte[] bytes)
    {
        var start = DirectoryOf(zip);
        byte[] changed = [.. zip[..start], .. bytes, .. zip[start..]];
        BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(changed.Length - 6), start + bytes.Length);
        return changed;
    }

    /// <summary>
    /// Gives the last entry of a ZIP file an extra field, in its record of the directory or in the header before its data.
    /// </summary>
    /// <param name="zip">The ZIP bytes, without extra fields.</param>
    /// <param name="name">The name of the last entry.</param>
    /// <param name="extra">The extra field.</param>
    /// <param name="inDirectory">Whether the directory's record gets it.</param>
    /// <returns>The changed ZIP bytes.</returns>
    private static byte[] WithExtra(byte[] zip, string name, byte[] extra, bool inDirectory)
    {
        var text = Encoding.UTF8.GetBytes(name);
        var start = DirectoryOf(zip);
        var end = zip.Length - 22;
        var record = end - 46 - text.Length;
        var header = BinaryPrimitives.ReadInt32LittleEndian(zip.AsSpan(record + 42));
        byte[] changed = [.. zip];
        BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(inDirectory ? record + 30 : header + 28), (ushort)extra.Length);
        if (inDirectory)
        {
            BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(end + 12), end - start + extra.Length);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(end + 16), start + extra.Length);
        }

        var place = inDirectory ? end : header + 30 + text.Length;
        return [.. changed[..place], .. extra, .. changed[place..]];
    }

    /// <summary>
    /// The CRC-32 of bytes, as ZIP writes it.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The checksum.</returns>
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320);
            }
        }

        return ~crc;
    }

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
    private static X509Certificate2 TimeStamping(TestAuthority authority) => TimeStamps.Service(authority, Now);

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
    /// Changes a CAdES signature of the document outside what its signers signed (unsigned attributes, certificates).
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="change">The change.</param>
    /// <param name="document">What the signature signs (the document by default).</param>
    /// <returns>The signature changed.</returns>
    private static byte[] Changed(byte[] signature, Action<SignedCms> change, byte[]? document = null)
    {
        var cms = new SignedCms(new ContentInfo(document ?? Document), detached: true);
        cms.Decode(signature);
        change(cms);
        return cms.Encode();
    }

    /// <summary>
    /// Adds the validation data of the long-term levels to a signature: the references and, when an answer is given or an
    /// authority carried, the certificates and the answers themselves.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="answer">The OCSP answer to keep, or <see langword="null"/> for none.</param>
    /// <param name="authority">The certificate of the authority to carry, or <see langword="null"/>.</param>
    /// <returns>The signature with the data.</returns>
    private static byte[] WithData(byte[] signature, byte[]? answer, X509Certificate2? authority = null) => Changed(signature, cms =>
    {
        var signer = cms.SignerInfos[0];
        static byte[] List(params byte[][] values)
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                foreach (var value in values)
                {
                    writer.WriteEncodedValue(value);
                }
            }

            return writer.Encode();
        }

        signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.21", List()));
        signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.22", List()));
        if (answer is not null || authority is not null)
        {
            signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.23", List((authority ?? signer.Certificate!).RawData)));
        }

        if (answer is not null)
        {
            var values = new AsnWriter(AsnEncodingRules.DER);
            using (values.PushSequence())
            using (values.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
            {
                values.WriteEncodedValue(List(answer));
            }

            signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.24", values.Encode()));
        }
    });

    /// <summary>
    /// The signer of a CAdES signature who signed with a certificate (the encoding sorts the signers).
    /// </summary>
    /// <param name="cms">The signature.</param>
    /// <param name="certificate">The signer's certificate.</param>
    /// <returns>The signer.</returns>
    private static SignerInfo SignerOf(SignedCms cms, X509Certificate2 certificate)
        => cms.SignerInfos.Cast<SignerInfo>().Single(s => s.Certificate?.Thumbprint == certificate.Thumbprint);

    /// <summary>
    /// An RFC 3161 time-stamp token of bytes (SHA-256), signed by a time-stamping service.
    /// </summary>
    /// <param name="data">The bytes it covers.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <returns>The token.</returns>
    private static byte[] Token(byte[] data, X509Certificate2 service, DateTimeOffset at) => TimeStamps.Token(data, service, at);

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
    private DocumentSignatureVerifier Verifier() => new(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
}
