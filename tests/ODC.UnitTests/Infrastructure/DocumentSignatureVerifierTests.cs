using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Web.Features.Documents;
using ODC.Web.Features.Documents.Domain;
using ODC.Web.Features.Signing;
using ODC.Web.Infrastructure.Signatures;
using ODC.Web.Shared.Kernel;
using ODC.Web.Shared.Signatures;

namespace ODC.UnitTests.Infrastructure;

/// <summary>
/// The server's verification of document signatures (review C1, H2, H3) with a test certification authority: the
/// signature value, the certificate (qualified, for signing, of a CA of the trust list, the signer's, in force), the
/// bytes it covers (the document, the PDF byte ranges, the ASiC data file), appended signatures keeping the earlier ones
/// and what the server cannot verify (XAdES) kept or refused by the settings.
/// </summary>
public sealed class DocumentSignatureVerifierTests : IDisposable
{
    /// <summary>
    /// The document every test signs.
    /// </summary>
    private static readonly byte[] Document = Encoding.UTF8.GetBytes("Наказ № 1 про організацію документообігу");

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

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
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");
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
    public void An_xml_signature_is_kept_as_checked_in_the_browser_only_unless_the_server_must_verify()
    {
        var xml = Xades(Document, _signer);

        var kept = Verifier().Verify(Evidence(SignatureFormat.XAdES, xml));
        Assert.True(kept.IsSuccess, kept.Error?.Message);
        Assert.Equal(SignatureCheck.Library, kept.Value!.Check);
        Assert.Equal(_signer.SerialNumber, kept.Value!.Certificate.SerialNumber);

        var refused = Verifier(required: true).Verify(Evidence(SignatureFormat.XAdES, xml));
        Assert.Equal("signature_unverifiable", Code(refused));
        Assert.Equal(ErrorType.Unavailable, refused.Error!.Type);
        Assert.Equal("signature_document_mismatch", Code(Verifier().Verify(Evidence(SignatureFormat.XAdES, Xades(Encoding.UTF8.GetBytes("Інше"), _signer)))));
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
    /// <returns>The evidence.</returns>
    private static SignatureEvidence Evidence(SignatureFormat format, byte[] signed, byte[]? previous = null, byte[]? document = null)
        => new(format, document ?? Document, signed, previous is null ? null : new ReadOnlyMemory<byte>?(previous), Now.AddDays(-1), Now.AddMinutes(10), Now, "Шевченко", "Тарас", "Григорович");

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
    /// <returns>The signed PDF.</returns>
    private static byte[] Pdf(byte[] pdf, X509Certificate2 certificate)
    {
        const int Reserved = 16384;
        string Range(int a, int b, int c) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0 {a,10} {b,10} {c,10}");
        var head = Encoding.ASCII.GetString(pdf) + "2 0 obj << /Type /Sig /Filter /Adobe.PPKLite /ByteRange [";
        var middle = "] /Contents ";
        var tail = " >> endobj\n%%EOF\n";
        var length1 = head.Length + Range(0, 0, 0).Length + middle.Length;
        var offset2 = length1 + Reserved + 2;
        var text = head + Range(length1, offset2, tail.Length) + middle + "<" + new string('0', Reserved) + ">" + tail;
        var bytes = Encoding.ASCII.GetBytes(text);
        var signed = bytes.AsSpan(0, length1).ToArray().Concat(bytes.AsSpan(offset2).ToArray()).ToArray();
        var hex = Convert.ToHexString(Cades(signed, certificate));
        Encoding.ASCII.GetBytes(hex).CopyTo(bytes, length1 + 1);
        return bytes;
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
    private static byte[] Xades(byte[] data, X509Certificate2 certificate) => Encoding.UTF8.GetBytes(
        "<ds:Signature xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\"><ds:SignedInfo><ds:Reference URI=\"nakaz.txt\">"
        + "<ds:DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/>"
        + $"<ds:DigestValue>{Convert.ToBase64String(SHA256.HashData(data))}</ds:DigestValue></ds:Reference></ds:SignedInfo>"
        + $"<ds:SignatureValue>AA==</ds:SignatureValue><ds:KeyInfo><ds:X509Data><ds:X509Certificate>{Convert.ToBase64String(certificate.RawData)}</ds:X509Certificate>"
        + "</ds:X509Data></ds:KeyInfo></ds:Signature>");

    /// <summary>
    /// The verifier with the test authority as the trust list and no library for the national algorithms.
    /// </summary>
    /// <param name="required">Whether the server must verify every signature itself.</param>
    /// <returns>The verifier.</returns>
    private DocumentSignatureVerifier Verifier(bool required = false)
        => new(_authority.Trust, new NoNationalLibrary(), Options.Create(new SigningOptions { Iit = new IitOptions { Required = required } }));

    /// <summary>
    /// A server without the IIT library.
    /// </summary>
    private sealed class NoNationalLibrary : INationalSignatures
    {
        /// <inheritdoc />
        public NationalSignatureResult Verify(byte[] signature, byte[] document, X509Certificate2 signer) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureState Describe() => throw new NotSupportedException();
    }
}
