using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// What the tests of the builders of long-term copies need: two signers, a time-stamping service the trust list holds, the answers
/// about all of them, and the server's verifier.
/// </summary>
internal sealed class CopyWorld : IDisposable
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private readonly DateTimeOffset _now;

    /// <summary>
    /// The provider of every certificate.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The server's limits of PDF checks.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// Initializes a new instance of the <see cref="CopyWorld"/> class.
    /// </summary>
    /// <param name="now">The moment of the tests.</param>
    public CopyWorld(DateTimeOffset now)
    {
        _now = now;
        Signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), now.AddYears(-1), now.AddYears(1));
        Second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), now.AddYears(-1), now.AddYears(1));
        Service = TimeStamps.Service(_authority, now);
        Trust = _authority.TrustListing(Service);
        Verifier = new DocumentSignatureVerifier(Trust, new NoNationalLibrary(), _pdf, Xml);
    }

    /// <summary>
    /// Gets the server's limits of XML checks.
    /// </summary>
    public XadesInspection Xml { get; } = new(XadesLimits.Default);

    /// <summary>
    /// Gets the first signer.
    /// </summary>
    public X509Certificate2 Signer { get; }

    /// <summary>
    /// Gets the second signer.
    /// </summary>
    public X509Certificate2 Second { get; }

    /// <summary>
    /// Gets the time-stamping service.
    /// </summary>
    public X509Certificate2 Service { get; }

    /// <summary>
    /// Gets the trust list.
    /// </summary>
    public ICertificateTrust Trust { get; }

    /// <summary>
    /// Gets the verifier.
    /// </summary>
    public DocumentSignatureVerifier Verifier { get; }

    /// <summary>
    /// The answer of a time-stamping service.
    /// </summary>
    /// <param name="imprint">The digest.</param>
    /// <param name="service">Its certificate with the key.</param>
    /// <param name="at">The time.</param>
    /// <returns>The answer.</returns>
    public static TimeStampAnswer Answer(byte[] imprint, X509Certificate2 service, DateTimeOffset at)
    {
        var token = TimeStamps.Stamp(imprint, "2.16.840.1.101.3.4.2.1", [1], service, at);
        return new TimeStampAnswer(token, TimeStampTokens.Verify(token, null), null);
    }

    /// <summary>
    /// The answer of <see cref="Service"/>.
    /// </summary>
    /// <param name="imprint">The digest.</param>
    /// <returns>The answer.</returns>
    public TimeStampAnswer Answer(byte[] imprint) => Answer(imprint, Service, _now);

    /// <summary>
    /// A time-stamping service whose certificate ends at a chosen moment.
    /// </summary>
    /// <param name="end">The end.</param>
    /// <returns>The certificate with its key.</returns>
    public X509Certificate2 ServiceUntil(DateTimeOffset end) => _authority.Issue(
        new X500DistinguishedName("CN=Інша служба позначок часу"),
        _now.AddYears(-1),
        end,
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(TimeStamps.TimeStamping) }, critical: true)]);

    /// <summary>
    /// What a version is made of: the chains and an answer about every certificate.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="document">The signed document when it is not in the file.</param>
    /// <param name="answer">The authority.</param>
    /// <returns>The source.</returns>
    public LongTermCopySource Source(byte[] file, byte[]? document, Func<byte[], TimeStampAnswer> answer)
    {
        var evidence = new CertificateEvidence();
        evidence.Add(_authority.Root);
        foreach (var certificate in new[] { Signer, Second, Service })
        {
            evidence.OcspAnswers.Add(StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, _now)));
        }

        return new LongTermCopySource(file, document, evidence, EvidenceDigest.Sha256, (imprint, _) => Task.FromResult(answer(imprint)));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Signer.Dispose();
        Second.Dispose();
        Service.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        Xml.Dispose();
    }
}
