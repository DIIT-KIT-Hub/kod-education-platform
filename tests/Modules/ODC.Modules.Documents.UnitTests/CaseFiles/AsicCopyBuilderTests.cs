using System.IO.Compression;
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
/// The long-term copies of ASiC containers: the signature file inside is extended, every other entry keeps its very bytes, the media
/// type stands first and is not compressed; whatever was changed on the way is refused.
/// </summary>
public sealed class AsicCopyBuilderTests : IDisposable
{
    /// <summary>
    /// The name of the signed file, which needs UTF-8.
    /// </summary>
    private const string Name = "наказ.txt";

    /// <summary>
    /// The signed file.
    /// </summary>
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("Наказ № 7 про архів, про архів і ще раз про архів");

    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = DocumentWorld.Start;

    /// <summary>
    /// The people, the service and the answers.
    /// </summary>
    private readonly CopyWorld _world = new(Now);

    /// <summary>
    /// The builder of containers with XAdES inside.
    /// </summary>
    private readonly AsicCopyBuilder _xades;

    /// <summary>
    /// The builder of containers with CAdES inside.
    /// </summary>
    private readonly AsicCopyBuilder _cades;

    /// <summary>
    /// Initializes a new instance of the <see cref="AsicCopyBuilderTests"/> class.
    /// </summary>
    public AsicCopyBuilderTests()
    {
        var verifier = _world.Verifier;
        var clock = new DocumentWorld.ManualClock(Now);
        _xades = new AsicCopyBuilder(new XadesCopyFile(verifier, _world.Trust, new NoNationalLibrary(), _world.Xml), verifier, clock);
        _cades = new AsicCopyBuilder(new CadesCopyFile(verifier, _world.Trust), verifier, clock);
    }

    [Theory]
    [InlineData(SignatureFormat.AsicS, SignatureFormat.XAdES, 1)]
    [InlineData(SignatureFormat.AsicE, SignatureFormat.XAdES, 1)]
    [InlineData(SignatureFormat.AsicE, SignatureFormat.XAdES, 2)]
    [InlineData(SignatureFormat.AsicS, SignatureFormat.CAdES, 1)]
    [InlineData(SignatureFormat.AsicS, SignatureFormat.CAdES, 2)]
    public async Task Every_signature_of_a_container_gets_a_stamp_at_every_renewal(SignatureFormat format, SignatureFormat inside, int signers)
    {
        var builder = inside == SignatureFormat.CAdES ? _cades : _xades;
        var current = Signed(format, inside, signers);
        Assert.Equal((0, signers, null), StateOf(await builder.ReadAsync(current, Token())));

        for (var count = 1; count <= 3; count++)
        {
            var outcome = await ExtendAsync(builder, current);
            var copy = outcome.Content!;

            Assert.Equal(signers, outcome.Stamps.Count);
            Assert.True(await builder.CheckAsync(current, copy, null, outcome.Stamp!, Token()));
            var reading = await builder.ReadAsync(copy, Token());
            Assert.Equal((count * signers, signers, null), StateOf(reading));
            Assert.All(reading.Subjects, static s => Assert.True(s.IsCovered));

            // The media type is the first entry, as it is, right after a header of 30 bytes and its name.
            Assert.Equal(0, BitConverter.ToUInt16(copy, 8));
            Assert.Equal("mimetypeapplication/vnd.etsi.asic-", Encoding.ASCII.GetString(copy, 30, 34));
            Assert.Equal(Content, SafeZip.Read(copy)![Name]);
            current = copy;
        }
    }

    [Fact]
    public async Task The_certificate_that_ends_first_decides_when_to_renew()
    {
        using var shorter = _world.ServiceUntil(Now.AddMonths(3));
        var file = Signed(SignatureFormat.AsicE, SignatureFormat.XAdES, 2);
        var asked = 0;

        var outcome = await _xades.ExtendAsync(_world.Source(file, null, imprint => ++asked == 1 ? _world.Answer(imprint) : CopyWorld.Answer(imprint, shorter, Now)), Token());

        Assert.Equal(shorter.Thumbprint, outcome.Stamp!.Stamp!.Authority.Thumbprint);
        Assert.True(await _xades.CheckAsync(file, outcome.Content!, null, outcome.Stamp, Token()));
        Assert.False(await _xades.CheckAsync(file, outcome.Content!, null, outcome.Stamps[0], Token()));
    }

    [Fact]
    public async Task A_container_gets_the_stamps_of_all_its_signatures_or_none()
    {
        var asked = 0;

        var outcome = await _xades.ExtendAsync(
            _world.Source(Signed(SignatureFormat.AsicE, SignatureFormat.XAdES, 2), null, imprint => ++asked == 1 ? _world.Answer(imprint) : new TimeStampAnswer(null, null, EvidenceFailure.AuthorityUnavailable)),
            Token());

        Assert.Equal((2, LongTermCopyFailure.AuthorityUnavailable, null), (asked, outcome.Failure, outcome.Content));
    }

    [Theory]
    [InlineData(SignatureFormat.XAdES)]
    [InlineData(SignatureFormat.CAdES)]
    public async Task A_changed_container_is_refused(SignatureFormat inside)
    {
        var builder = inside == SignatureFormat.CAdES ? _cades : _xades;
        var signed = SafeZip.Read(Signed(SignatureFormat.AsicS, inside, 1))!;

        // The data is stored without compression here, so packing it again changes the entry and not the file in it.
        var original = SignedElsewhere.Container(CompressionLevel.NoCompression, [.. signed.Select(static e => (e.Key, e.Value))]);
        var outcome = await ExtendAsync(builder, original);
        var container = AsicContainer.Read(outcome.Content!, SignatureFormat.AsicS)!;
        var data = container.Parts.Single(static p => p.Name == Name);
        Task<bool> Check(byte[] changed) => builder.CheckAsync(original, changed, null, outcome.Stamp!, Token());

        Assert.True(await Check(outcome.Content!));
        Assert.False(await Check(original));
        Assert.False(await Check([.. outcome.Content!, 0]));
        Assert.False(await Check(container.With(Of(Content)).Write()));
        Assert.False(await Check(container.With(Of("інший"u8.ToArray())).Write()));
        Assert.False(await Check(new AsicContainer([.. container.Parts, data with { Name = "other.txt", EncodedName = "other.txt"u8.ToArray() }]).Write()));
        Assert.False(await Check(new AsicContainer([.. container.Parts.Skip(1), container.Parts[0]]).Write()));
        Assert.False(await Check(new AsicContainer([.. container.Parts.Where(p => p != data)]).Write()));
    }

    [Fact]
    public async Task A_container_of_another_kind_is_not_handled()
    {
        Assert.True(_xades.Handles(SignatureFormat.AsicS, SignatureFormat.XAdES));
        Assert.True(_xades.Handles(SignatureFormat.AsicE, SignatureFormat.XAdES));
        Assert.True(_cades.Handles(SignatureFormat.AsicS, SignatureFormat.CAdES));
        Assert.False(_xades.Handles(SignatureFormat.AsicS, SignatureFormat.CAdES));
        Assert.False(_xades.Handles(SignatureFormat.XAdES, null));
        Assert.Equal((LongTermCopyForm.AsicXadesArchiveTimeStamp, LongTermCopyForm.AsicCadesArchiveV3), (_xades.Form, _cades.Form));

        // ASiC-E with CAdES has an archive manifest of its own, which the cabinet does not write.
        Assert.False(_cades.Handles(SignatureFormat.AsicE, SignatureFormat.CAdES));
        Assert.False(_xades.Handles(SignatureFormat.AsicE, SignatureFormat.CAdES));
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _cades.ReadAsync(Signed(SignatureFormat.AsicE, SignatureFormat.XAdES, 1), Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _xades.ReadAsync(Signed(SignatureFormat.AsicS, SignatureFormat.CAdES, 1), Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _xades.ReadAsync(Content, Token())).Failure);
    }

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    /// <summary>
    /// The cancellation token of the test.
    /// </summary>
    /// <returns>The token.</returns>
    private static CancellationToken Token() => TestContext.Current.CancellationToken;

    /// <summary>
    /// What a reading says of the time-stamps.
    /// </summary>
    /// <param name="reading">The reading.</param>
    /// <returns>How many there are, how many the next version takes, and the failure.</returns>
    private static (int Count, int Needed, LongTermCopyFailure? Failure) StateOf(LongTermCopyReading reading) => (reading.StampCount, reading.StampsNeeded, reading.Failure);

    /// <summary>
    /// The signed file with a content, as a replacement of its entry.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The replacement.</returns>
    private static Dictionary<string, byte[]> Of(byte[] content) => new(StringComparer.Ordinal) { [Name] = content };

    /// <summary>
    /// A container of the file.
    /// </summary>
    /// <param name="format">ASiC-S or ASiC-E.</param>
    /// <param name="inside">The kind of the signatures.</param>
    /// <param name="signers">How many people signed, two at most.</param>
    /// <returns>The container.</returns>
    private byte[] Signed(SignatureFormat format, SignatureFormat inside, int signers)
    {
        X509Certificate2[] certificates = signers == 1 ? [_world.Signer] : [_world.Signer, _world.Second];
        return inside == SignatureFormat.CAdES
            ? SignedElsewhere.Asic(Name, Content, SignedElsewhere.Cades(Content, detached: true, certificates))
            : SignedElsewhere.XmlAsic(format, Content, Now.AddMinutes(-1), certificates);
    }

    /// <summary>
    /// Extends a container.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="file">The container.</param>
    /// <returns>The new version with its stamps.</returns>
    private async Task<LongTermCopyOutcome> ExtendAsync(AsicCopyBuilder builder, byte[] file)
    {
        var outcome = await builder.ExtendAsync(_world.Source(file, null, _world.Answer), Token());
        Assert.Null(outcome.Failure);
        return outcome;
    }
}
