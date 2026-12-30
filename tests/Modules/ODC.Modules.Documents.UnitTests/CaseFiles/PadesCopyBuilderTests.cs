using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The long-term copies of signed PDFs: every kind of file gets validation data and a document time-stamp by appended bytes alone,
/// and the server's own reader and verifier accept the result; whatever was changed on the way is refused.
/// </summary>
public sealed class PadesCopyBuilderTests : IDisposable
{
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
    /// The signer.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// The time-stamping service.
    /// </summary>
    private readonly X509Certificate2 _service;

    /// <summary>
    /// The builder.
    /// </summary>
    private readonly PadesCopyBuilder _builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="PadesCopyBuilderTests"/> class.
    /// </summary>
    public PadesCopyBuilderTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1));
        _service = TimeStamps.Service(_authority, Now);
        var trust = _authority.TrustListing(_service);
        _builder = new PadesCopyBuilder(_pdf, new DocumentSignatureVerifier(trust, new NoNationalLibrary(), _pdf, _xml), trust, new DocumentWorld.ManualClock(Now));
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(0, true, false)]
    [InlineData(0, false, true)]
    [InlineData(1, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, false, false)]
    [InlineData(2, true, false)]
    public async Task Every_kind_of_file_takes_three_stamps_in_a_row(int section, bool isIndirect, bool hasStore)
    {
        var original = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2), (SignedPdfs.Section)section, isIndirect, hasStore);
        var current = original;
        for (var count = 1; count <= 3; count++)
        {
            var (content, stamp) = await ExtendAsync(current, Data((byte)count));

            Assert.True(content.AsSpan(0, current.Length).SequenceEqual(current));
            Assert.True(await _builder.CheckAsync(current, content, null, stamp, Token()));
            Assert.Equal(SignedPdfs.EndsWithTable(original), SignedPdfs.EndsWithTable(content));
            var reading = await _builder.ReadAsync(content, Token());
            Assert.Equal((count, null), (reading.StampCount, reading.Failure));

            // The signer, the authority of the signature's stamp and one of every document time-stamp.
            Assert.Equal(2 + count, reading.Subjects.Count);
            current = content;
        }
    }

    [Fact]
    public async Task A_stamp_without_the_certificate_of_its_service_is_kept_too()
    {
        // Review R3-E01: the verifier took the certificate from the trust list, the copy called the file unreadable.
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2));
        var start = pdf.AsSpan().LastIndexOf("/Contents <"u8) + "/Contents <"u8.Length;
        var length = pdf.AsSpan(start).IndexOf((byte)'>');
        var cms = new SignedCms();
        cms.Decode(Convert.FromHexString(Encoding.ASCII.GetString(pdf, start, length)));
        var signer = cms.SignerInfos[0];
        var stamp = signer.UnsignedAttributes[0].Values[0];
        signer.RemoveUnsignedAttribute(stamp);
        signer.AddUnsignedAttribute(new AsnEncodedData(stamp.Oid!, TimeStamps.WithoutCertificates(stamp.RawData)));
        pdf.AsSpan(start, length).Fill((byte)'0');
        Encoding.ASCII.GetBytes(Convert.ToHexString(cms.Encode())).CopyTo(pdf, start);

        var reading = await _builder.ReadAsync(pdf, Token());

        Assert.Null(reading.Failure);
        Assert.Equal(_service.Thumbprint, Assert.Single(reading.Subjects, static s => s.IsStampAuthority).Certificate.Thumbprint);
        var (content, added) = await ExtendAsync(pdf, Data(1));
        Assert.True(await _builder.CheckAsync(pdf, content, null, added, Token()));
    }

    [Fact]
    public async Task Several_signatures_are_kept_under_one_stamp()
    {
        using var second = _authority.Issue(TestAuthority.Person("Франко", "Іван Якович"), Now.AddYears(-1), Now.AddYears(1));
        var pdf = SignedElsewhere.Pdf(SignedElsewhere.PlainPdf(), _signer, second);

        var (content, stamp) = await ExtendAsync(pdf, Data(1));

        Assert.True(await _builder.CheckAsync(pdf, content, null, stamp, Token()));
        Assert.Equal(1, (await _builder.ReadAsync(content, Token())).StampCount);
    }

    [Fact]
    public async Task Data_the_file_already_holds_are_not_added_again()
    {
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2), hasStore: true);
        var evidence = new CertificateEvidence();
        evidence.Add(_signer);

        Assert.Same(pdf, PadesUpdates.AddValidationData(pdf, evidence));
        var (content, stamp) = await ExtendAsync(pdf, evidence);

        Assert.True(await _builder.CheckAsync(pdf, content, null, stamp, Token()));
    }

    [Fact]
    public void A_file_without_a_form_gets_one()
    {
        var (content, range) = PadesUpdates.AddTimeStamp(SignedElsewhere.PlainPdf(), PadesCopyBuilder.TokenSize);

        var file = PdfFile.Read(content, content.Length, new PdfBudget(PdfLimits.Default));
        var form = file.Resolve(file.Resolve(file.Trailer["Root"])!["AcroForm"])!;
        Assert.Single(form["Fields"]!.Items);
        Assert.True(form["SigFlags"]!.TryInteger(out var flags));
        Assert.Equal(3, flags);
        Assert.Equal(content.Length, range.End);
    }

    [Fact]
    public async Task A_token_larger_than_its_place_is_asked_for_again_with_more_room()
    {
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2));
        var nonce = Enumerable.Repeat((byte)1, PadesCopyBuilder.TokenSize).ToArray();
        var asked = 0;

        var outcome = await _builder.ExtendAsync(
            new LongTermCopySource(pdf, null, Data(1), EvidenceDigest.Sha256, (imprint, _) =>
            {
                asked++;
                return Task.FromResult(Answer(imprint, nonce));
            }),
            Token());

        Assert.Equal((2, null), (asked, outcome.Failure));
        Assert.True(await _builder.CheckAsync(pdf, outcome.Content!, null, outcome.Stamp!, Token()));
    }

    [Fact]
    public async Task A_version_that_is_not_the_former_one_with_one_right_stamp_is_refused()
    {
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2));
        var (content, stamp) = await ExtendAsync(pdf, Data(1));
        var (twice, second) = await ExtendAsync(content, Data(2));

        // Nothing added, two stamps at once, another token than the one received.
        Assert.False(await _builder.CheckAsync(pdf, pdf, null, stamp, Token()));
        Assert.False(await _builder.CheckAsync(pdf, twice, null, second, Token()));
        Assert.False(await _builder.CheckAsync(pdf, content, null, second, Token()));

        // A byte of the signed document, one the stamp covers, one behind the file.
        Assert.False(await _builder.CheckAsync(pdf, Changed(content, 20), null, stamp, Token()));
        Assert.False(await _builder.CheckAsync(pdf, Changed(content, content.Length - 3), null, stamp, Token()));
        Assert.False(await _builder.CheckAsync(pdf, [.. content, (byte)'\n', (byte)'%', (byte)'x'], null, stamp, Token()));
    }

    [Fact]
    public async Task A_stamp_of_other_bytes_is_refused()
    {
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2));

        var outcome = await _builder.ExtendAsync(
            new LongTermCopySource(pdf, null, Data(1), EvidenceDigest.Sha256, (_, _) => Task.FromResult(Answer(SHA256.HashData("інше"u8), [1]))),
            Token());

        Assert.False(await _builder.CheckAsync(pdf, outcome.Content!, null, outcome.Stamp!, Token()));
    }

    [Fact]
    public async Task A_silent_authority_leaves_nothing()
    {
        var pdf = SignedPdfs.Sign(_signer, _service, Now.AddHours(-2));

        var outcome = await _builder.ExtendAsync(
            new LongTermCopySource(pdf, null, Data(1), EvidenceDigest.Sha256, static (_, _) => Task.FromResult(new TimeStampAnswer(null, null, EvidenceFailure.AuthorityUnavailable))),
            Token());

        Assert.Equal((null, LongTermCopyFailure.AuthorityUnavailable), (outcome.Content, outcome.Failure));
    }

    [Fact]
    public async Task Files_the_strict_reader_refuses_are_not_extended()
    {
        var encrypted = Encoding.Latin1.GetBytes(PdfFixture.Write(
            "/Root 1 0 R /Encrypt 3 0 R",
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            (3, "<< /Filter /Standard >>")));

        Assert.Equal(LongTermCopyFailure.Encrypted, (await _builder.ReadAsync(encrypted, Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync("%PDF-1.7 nothing"u8.ToArray(), Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync(SignedElsewhere.PlainPdf(), Token())).Failure);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _signer.Dispose();
        _service.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
    }

    /// <summary>
    /// The token of the running test.
    /// </summary>
    /// <returns>The token.</returns>
    private static CancellationToken Token() => TestContext.Current.CancellationToken;

    /// <summary>
    /// Changes one byte of a file.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="at">Which one.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] Changed(byte[] content, int at)
    {
        var changed = content.ToArray();
        changed[at] ^= 1;
        return changed;
    }

    /// <summary>
    /// Validation data: the chain of the service and an answer.
    /// </summary>
    /// <param name="number">Tells the answers apart.</param>
    /// <returns>The data.</returns>
    private CertificateEvidence Data(byte number)
    {
        var evidence = new CertificateEvidence { OcspAnswers = [[0x30, 0x03, 0x02, 0x01, number]] };
        evidence.Add(_service);
        evidence.Add(_authority.Root);
        return evidence;
    }

    /// <summary>
    /// The answer of the service.
    /// </summary>
    /// <param name="imprint">The digest.</param>
    /// <param name="nonce">The nonce.</param>
    /// <returns>The answer.</returns>
    private TimeStampAnswer Answer(byte[] imprint, byte[] nonce)
    {
        var token = TimeStamps.Stamp(imprint, "2.16.840.1.101.3.4.2.1", nonce, _service, Now);
        return new TimeStampAnswer(token, TimeStampTokens.Verify(token, null), null);
    }

    /// <summary>
    /// Extends a file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="evidence">What it lacks.</param>
    /// <returns>The new version and its stamp.</returns>
    private async Task<(byte[] Content, TimeStampAnswer Stamp)> ExtendAsync(byte[] pdf, CertificateEvidence evidence)
    {
        Assert.Null((await _builder.ReadAsync(pdf, Token())).Failure);
        var outcome = await _builder.ExtendAsync(new LongTermCopySource(pdf, null, evidence, EvidenceDigest.Sha256, (imprint, _) => Task.FromResult(Answer(imprint, [1]))), Token());
        Assert.Null(outcome.Failure);
        return (outcome.Content!, outcome.Stamp!);
    }
}
