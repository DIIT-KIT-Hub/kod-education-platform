using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The long-term copies of CAdES files: every signer gets a time-stamp of their own, all of them are told to the caller, and the
/// server's verifier accepts the result; whatever was changed on the way is refused.
/// </summary>
public sealed class CadesCopyBuilderTests : IDisposable
{
    /// <summary>
    /// The signed document.
    /// </summary>
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("Договір № 7");

    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = DocumentWorld.Start;

    /// <summary>
    /// The provider of every certificate.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The server's limits of PDF checks.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The server's limits of XML checks.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// The first signer.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// The second signer.
    /// </summary>
    private readonly X509Certificate2 _second;

    /// <summary>
    /// The time-stamping service.
    /// </summary>
    private readonly X509Certificate2 _service;

    /// <summary>
    /// The builder.
    /// </summary>
    private readonly CadesCopyBuilder _builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="CadesCopyBuilderTests"/> class.
    /// </summary>
    public CadesCopyBuilderTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        _second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), Now.AddYears(-1), Now.AddYears(1));
        _service = TimeStamps.Service(_authority, Now);
        var trust = _authority.TrustListing(_service);
        var verifier = new DocumentSignatureVerifier(trust, new NoNationalLibrary(), _pdf, _xml);
        _builder = new CadesCopyBuilder(verifier, verifier, trust, new DocumentWorld.ManualClock(Now));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 2)]
    public async Task Every_signer_gets_a_stamp_at_every_renewal(bool detached, int signers)
    {
        var document = detached ? Content : null;
        X509Certificate2[] certificates = signers == 1 ? [_signer] : [_signer, _second];
        var current = SignedElsewhere.Cades(Content, detached, certificates);
        var first = await _builder.ReadAsync(current, Token());
        Assert.Equal((0, signers, null), (first.StampCount, first.StampsNeeded, first.Failure));
        Assert.All(first.Subjects, static s => Assert.False(s.IsCovered));

        for (var count = 1; count <= 3; count++)
        {
            var outcome = await ExtendAsync(current, document);

            Assert.Equal(signers, outcome.Stamps.Count);
            Assert.True(await _builder.CheckAsync(current, outcome.Content!, document, outcome.Stamp!, Token()));
            var reading = await _builder.ReadAsync(outcome.Content!, Token());
            Assert.Equal((count * signers, signers, null), (reading.StampCount, reading.StampsNeeded, reading.Failure));

            // The signers and the one authority of all the time-stamps, which is asked about once.
            Assert.Equal(signers + 1, reading.Subjects.Count);
            Assert.Equal(_service.Thumbprint, Assert.Single(reading.NewestStamps).Certificate.Thumbprint);
            Assert.All(reading.Subjects, static s => Assert.True(s.IsCovered));
            current = outcome.Content!;
        }
    }

    [Fact]
    public async Task The_certificate_that_ends_first_decides_when_to_renew()
    {
        using var shorter = Service(Now.AddMonths(3));
        var file = SignedElsewhere.Cades(Content, detached: true, _signer, _second);
        var asked = 0;

        var outcome = await _builder.ExtendAsync(Source(file, Content, imprint => Answer(imprint, ++asked == 1 ? _service : shorter)), Token());

        Assert.Equal(2, outcome.Stamps.Count);
        Assert.Equal(shorter.Thumbprint, outcome.Stamp!.Stamp!.Authority.Thumbprint);
        Assert.True(await _builder.CheckAsync(file, outcome.Content!, Content, outcome.Stamp, Token()));

        // A stamp that is not the one to end first would plan the renewal too late.
        Assert.False(await _builder.CheckAsync(file, outcome.Content!, Content, outcome.Stamps[0], Token()));

        // The time-stamp of one signer does not protect the signature of the other.
        var reading = await _builder.ReadAsync(outcome.Content!, Token());
        Assert.Equal(2, reading.NewestStamps.Count);
        Assert.False(LongTermCopyGathering.HasLapsed(reading, Now.AddMonths(2)));
        Assert.True(LongTermCopyGathering.HasLapsed(reading, Now.AddMonths(4)));
    }

    [Fact]
    public async Task The_time_stamp_of_a_signature_proves_when_it_was_made()
    {
        var file = SignedElsewhere.Stamp(SignedElsewhere.Cades(Content, detached: false, _signer), _service, Now.AddHours(-2));

        var reading = await _builder.ReadAsync(file, Token());

        Assert.Equal((0, 2), (reading.StampCount, reading.Subjects.Count));
        Assert.All(reading.Subjects, static s => Assert.Equal(Now.AddHours(-2), s.At));
        var outcome = await ExtendAsync(file, null);
        Assert.True(await _builder.CheckAsync(file, outcome.Content!, null, outcome.Stamp!, Token()));
    }

    [Fact]
    public async Task A_stamp_without_the_certificate_of_its_service_is_kept_too()
    {
        // Review R3-E01: the service's certificate stands in the trust list, not in the file.
        var cms = new SignedCms();
        cms.Decode(SignedElsewhere.Cades(Content, detached: false, _signer));
        var signer = cms.SignerInfos[0];
        var token = TimeStamps.WithoutCertificates(TimeStamps.Token(signer.GetSignature(), _service, Now.AddHours(-2)));
        signer.AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.14", token));
        var file = cms.Encode();

        var reading = await _builder.ReadAsync(file, Token());

        Assert.Null(reading.Failure);
        Assert.Equal(_service.Thumbprint, Assert.Single(reading.Subjects, static s => s.IsStampAuthority).Certificate.Thumbprint);
        var outcome = await ExtendAsync(file, null);
        Assert.True(await _builder.CheckAsync(file, outcome.Content!, null, outcome.Stamp!, Token()));
    }

    [Fact]
    public async Task Without_the_document_of_a_detached_signature_nobody_is_asked()
    {
        var file = SignedElsewhere.Cades(Content, detached: true, _signer);
        var asked = 0;
        TimeStampAnswer Count(byte[] imprint)
        {
            asked++;
            return Answer(imprint, _service);
        }

        Assert.Equal(LongTermCopyFailure.OriginalDamaged, (await _builder.ExtendAsync(Source(file, null, Count), Token())).Failure);
        Assert.Equal(LongTermCopyFailure.CheckFailed, (await _builder.ExtendAsync(Source(file, "інший"u8.ToArray(), Count), Token())).Failure);
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task A_file_gets_the_stamps_of_all_its_signers_or_none()
    {
        var file = SignedElsewhere.Cades(Content, detached: true, _signer, _second);
        var asked = 0;

        var outcome = await _builder.ExtendAsync(
            Source(file, Content, imprint => ++asked == 1 ? Answer(imprint, _service) : new TimeStampAnswer(null, null, EvidenceFailure.AuthorityUnavailable)),
            Token());

        Assert.Equal(2, asked);
        Assert.Equal(LongTermCopyFailure.AuthorityUnavailable, outcome.Failure);
        Assert.Null(outcome.Content);
        Assert.Empty(outcome.Stamps);
    }

    [Fact]
    public async Task A_changed_copy_is_refused()
    {
        var file = SignedElsewhere.Cades(Content, detached: true, _signer);
        var outcome = await ExtendAsync(file, Content);
        var copy = outcome.Content!;
        var stamp = outcome.Stamp!;

        Assert.True(await _builder.CheckAsync(file, copy, Content, stamp, Token()));
        Assert.False(await _builder.CheckAsync(file, Flip(copy, _signer.RawData), Content, stamp, Token()));
        Assert.False(await _builder.CheckAsync(file, copy, "інший"u8.ToArray(), stamp, Token()));
        Assert.False(await _builder.CheckAsync(file, file, Content, stamp, Token()));
        Assert.False(await _builder.CheckAsync(file, copy, Content, new TimeStampAnswer(null, null, EvidenceFailure.StampInvalid), Token()));

        // Two renewals at once are not one.
        var second = await ExtendAsync(copy, Content);
        Assert.False(await _builder.CheckAsync(file, second.Content!, Content, second.Stamp!, Token()));
    }

    [Fact]
    public async Task Only_a_plain_CAdES_file_is_extended()
    {
        Assert.True(_builder.Handles(SignatureFormat.CAdES, null));
        Assert.False(_builder.Handles(SignatureFormat.AsicE, SignatureFormat.CAdES));
        Assert.False(_builder.Handles(SignatureFormat.PAdES, null));

        var file = SignedElsewhere.Cades(Content, detached: true, _signer);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync(Content, Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync([.. file, 0], Token())).Failure);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _second.Dispose();
        _service.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
    }

    /// <summary>
    /// The cancellation token of the test.
    /// </summary>
    /// <returns>The token.</returns>
    private static CancellationToken Token() => TestContext.Current.CancellationToken;

    /// <summary>
    /// The answer of a time-stamping service.
    /// </summary>
    /// <param name="imprint">The digest.</param>
    /// <param name="service">Its certificate with the key.</param>
    /// <returns>The answer.</returns>
    private static TimeStampAnswer Answer(byte[] imprint, X509Certificate2 service)
    {
        var token = TimeStamps.Stamp(imprint, "2.16.840.1.101.3.4.2.1", [1], service, Now);
        return new TimeStampAnswer(token, TimeStampTokens.Verify(token, null), null);
    }

    /// <summary>
    /// A file with one byte changed in the middle of a part.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="part">The part.</param>
    /// <returns>The changed file.</returns>
    private static byte[] Flip(byte[] file, byte[] part)
    {
        var at = file.AsSpan().IndexOf(part.AsSpan());
        Assert.True(at >= 0);
        var changed = file.ToArray();
        changed[at + (part.Length / 2)] ^= 1;
        return changed;
    }

    /// <summary>
    /// A time-stamping service whose certificate ends at a chosen moment.
    /// </summary>
    /// <param name="end">The end.</param>
    /// <returns>The certificate with its key.</returns>
    private X509Certificate2 Service(DateTimeOffset end) => _authority.Issue(
        new X500DistinguishedName("CN=Інша служба позначок часу"),
        Now.AddYears(-1),
        end,
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(TimeStamps.TimeStamping) }, critical: true)]);

    /// <summary>
    /// What a version is made of: the chains and an answer about every certificate.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="document">The document of a detached signature.</param>
    /// <param name="answer">The authority.</param>
    /// <returns>The source.</returns>
    private LongTermCopySource Source(byte[] file, byte[]? document, Func<byte[], TimeStampAnswer> answer)
    {
        var evidence = new CertificateEvidence();
        evidence.Add(_authority.Root);
        foreach (var certificate in new[] { _signer, _second, _service })
        {
            evidence.OcspAnswers.Add(StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now)));
        }

        return new LongTermCopySource(file, document, evidence, EvidenceDigest.Sha256, (imprint, _) => Task.FromResult(answer(imprint)));
    }

    /// <summary>
    /// Extends a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="document">The document of a detached signature.</param>
    /// <returns>The new version with its stamps.</returns>
    private async Task<LongTermCopyOutcome> ExtendAsync(byte[] file, byte[]? document)
    {
        var outcome = await _builder.ExtendAsync(Source(file, document, imprint => Answer(imprint, _service)), Token());
        Assert.Null(outcome.Failure);
        return outcome;
    }
}
