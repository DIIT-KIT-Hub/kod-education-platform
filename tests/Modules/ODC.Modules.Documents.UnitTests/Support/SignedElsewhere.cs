using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Files signed outside the cabinet, made with the keys of a <see cref="TestAuthority"/>.
/// </summary>
internal static class SignedElsewhere
{
    /// <summary>
    /// The attribute of a signature time-stamp.
    /// </summary>
    private const string TimeStampAttribute = "1.2.840.113549.1.9.16.2.14";

    /// <summary>
    /// The room for the contents of a signature in a PDF, in hexadecimal digits.
    /// </summary>
    private const int ContentsLength = 16384;

    /// <summary>
    /// A CAdES file of one signature or of several over the same content.
    /// </summary>
    /// <param name="content">What is signed.</param>
    /// <param name="detached">Whether the content stays outside the file.</param>
    /// <param name="signers">The certificates of the signers with their keys.</param>
    /// <returns>The file.</returns>
    public static byte[] Cades(byte[] content, bool detached, params X509Certificate2[] signers)
    {
        var cms = new SignedCms(new ContentInfo(content), detached);
        foreach (var signer in signers)
        {
            cms.ComputeSignature(SignatureChecks.Signer(signer, new DateTimeOffset(signer.NotBefore.ToUniversalTime()).AddHours(1)));
        }

        return cms.Encode();
    }

    /// <summary>
    /// Puts a time-stamp on the first signature of a CAdES file.
    /// </summary>
    /// <param name="signature">The file.</param>
    /// <param name="service">The certificate of the time-stamping service with its key.</param>
    /// <param name="at">The time of the stamp.</param>
    /// <returns>The file with the stamp.</returns>
    public static byte[] Stamp(byte[] signature, X509Certificate2 service, DateTimeOffset at)
    {
        var cms = new SignedCms();
        cms.Decode(signature);
        var signer = cms.SignerInfos[0];
        signer.AddUnsignedAttribute(new AsnEncodedData(TimeStampAttribute, TimeStamps.Token(signer.GetSignature(), service, at)));
        return cms.Encode();
    }

    /// <summary>
    /// An ASiC-S container of one file and one CAdES signature.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="content">The file.</param>
    /// <param name="signature">The detached signature.</param>
    /// <returns>The container.</returns>
    public static byte[] Asic(string name, byte[] content, byte[] signature)
        => Container(CompressionLevel.Optimal, ("mimetype", Encoding.ASCII.GetBytes("application/vnd.etsi.asic-s+zip")), (name, content), ("META-INF/signature.p7s", signature));

    /// <summary>
    /// An ASiC container of one file with XAdES signatures, all in one signatures file.
    /// </summary>
    /// <param name="format">ASiC-S or ASiC-E.</param>
    /// <param name="content">The file.</param>
    /// <param name="at">The signing time the signatures state.</param>
    /// <param name="signers">The certificates of the signers with their keys.</param>
    /// <returns>The container.</returns>
    public static byte[] XmlAsic(SignatureFormat format, byte[] content, DateTimeOffset at, params X509Certificate2[] signers)
    {
        var isSimple = format == SignatureFormat.AsicS;
        var signatures = signers.Select((s, i) => XadesFixture.Signature(s, [("наказ.txt", content)], new XadesOptions { Id = $"S{i}", SigningTime = at })).ToArray();
        return Container(
            CompressionLevel.Optimal,
            ("mimetype", Encoding.ASCII.GetBytes(isSimple ? "application/vnd.etsi.asic-s+zip" : "application/vnd.etsi.asic-e+zip")),
            ("наказ.txt", content),
            (isSimple ? "META-INF/signatures.xml" : "META-INF/signatures001.xml", XadesFixture.SignaturesFile(signatures)));
    }

    /// <summary>
    /// A ZIP container.
    /// </summary>
    /// <param name="level">How its entries are compressed.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The container.</returns>
    public static byte[] Container(CompressionLevel level, params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entry, bytes) in entries)
            {
                using var stream = zip.CreateEntry(entry, level).Open();
                stream.Write(bytes);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// An unsigned PDF.
    /// </summary>
    /// <param name="title">What tells it from another one.</param>
    /// <returns>The file.</returns>
    public static byte[] PlainPdf(string title = "Order") => Encoding.Latin1.GetBytes(PdfFixture.Write(
        "/Root 1 0 R",
        (1, "<< /Type /Catalog /Pages 2 0 R >>"),
        (2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        (3, $"<< /Note ({title}) >>")));

    /// <summary>
    /// A PDF signed by several people one after another, each in an invisible field of their own.
    /// </summary>
    /// <param name="pdf">The unsigned file.</param>
    /// <param name="signers">The certificates of the signers with their keys.</param>
    /// <returns>The signed file.</returns>
    public static byte[] Pdf(byte[] pdf, params X509Certificate2[] signers)
    {
        var fields = new List<string>();
        for (var i = 0; i < signers.Length; i++)
        {
            var field = 10 + (2 * i);
            var signature = field + 1;
            fields.Add($"{field} 0 R");
            var update = PdfFixture.Append(
                Encoding.Latin1.GetString(pdf),
                "/Root 1 0 R",
                [
                    (1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{string.Join(' ', fields)}] /SigFlags 3 >> >>"),
                    (field, $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (S{i}) /Rect [0 0 0 0] /V {signature} 0 R >>"),
                    (signature, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', ContentsLength)}> >>"),
                ]);
            var (bytes, range) = PdfFixture.Sign(update);
            byte[] covered = [.. bytes.AsSpan(0, range.FirstLength), .. bytes.AsSpan(range.SecondOffset)];
            Encoding.ASCII.GetBytes(Convert.ToHexString(Cades(covered, detached: true, signers[i]))).CopyTo(bytes, range.FirstLength + 1);
            pdf = bytes;
        }

        return pdf;
    }
}
