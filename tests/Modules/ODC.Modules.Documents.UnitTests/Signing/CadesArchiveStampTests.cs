using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The archival form of CAdES (<c>archive-time-stamp-v3</c>): what is written keeps every byte of the file, what it stamps is
/// computed again here by other code, and whatever does not match is refused.
/// </summary>
public sealed class CadesArchiveStampTests : IDisposable
{
    /// <summary>
    /// SHA-256.
    /// </summary>
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";

    /// <summary>
    /// The archive time-stamp.
    /// </summary>
    private const string ArchiveStampOid = "0.4.0.1733.2.4";

    /// <summary>
    /// The index inside its token.
    /// </summary>
    private const string HashIndexOid = "0.4.0.19122.1.5";

    /// <summary>
    /// The signed document.
    /// </summary>
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("Договір № 7");

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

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
    /// The certificate of a signer.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// The certificate of the time-stamping service.
    /// </summary>
    private readonly X509Certificate2 _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="CadesArchiveStampTests"/> class.
    /// </summary>
    public CadesArchiveStampTests()
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddDays(-1), Now.AddYears(1));
        _service = TimeStamps.Service(_authority, Now);
    }

    /// <summary>
    /// Gets the real CAdES files by name (one row with an empty name when there is none, so the theory runs and skips).
    /// </summary>
    public static TheoryData<string> Samples
    {
        get
        {
            var names = Directory.Exists(SampleFolder())
                ? Directory.EnumerateFiles(SampleFolder(), "CAdES_*.p7s").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList()
                : [];
            return names.Count == 0 ? new TheoryData<string>(string.Empty) : new TheoryData<string>(names);
        }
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

    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, false)]
    [InlineData(false, 2, true)]
    [InlineData(true, 1, true)]
    public async Task Every_signer_gets_a_time_stamp_over_the_very_bytes_of_the_file(bool detached, int signers, bool isIndefinite)
    {
        using var second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), Now.AddDays(-1), Now.AddYears(1));
        X509Certificate2[] certificates = signers == 1 ? [_signer] : [_signer, second];
        var original = SignedElsewhere.Cades(Content, detached, certificates);
        if (isIndefinite)
        {
            original = CmsPieces.Of(original).Write(isIndefinite: true);
        }

        var result = await AddAsync(original, detached ? Content : null, Material());

        Assert.Null(result.Refusal);
        var copy = result.File!;
        AssertStamped(copy, Content);
        Assert.True(result.Addition!.IsVersionRaised);
        Assert.Equal(_authority.Root.RawData, Assert.Single(result.Addition.Certificates).Encoded.ToArray());
        Assert.Equal(2, result.Addition.RevocationData.Count);
        Assert.Equal(isIndefinite, copy[1] == 0x80);

        var check = (await CheckAsync(original, copy, detached ? Content : null)).Ok();
        Assert.Equal(signers, check.Stamps.Count);
        Assert.All(check.Stamps, stamp => Assert.Equal(new DateTimeOffset(_service.NotAfter.ToUniversalTime()), stamp.AuthorityValidTo));
    }

    [Fact]
    public async Task A_second_time_stamp_covers_the_first()
    {
        var original = SignedElsewhere.Cades(Content, detached: true, _signer);
        var first = (await AddAsync(original, Content, Material())).File!;

        var second = (await AddAsync(first, Content, CadesArchiveMaterial.None)).File!;

        AssertStamped(second, Content);
        var index = IndexOf(StampsOf(second)[^1]);
        Assert.Equal(CmsPieces.Of(first).Signers[0].Attributes.Count, index.Attributes.Count);
        Assert.True((await CheckAsync(first, second, Content)).IsSuccess);

        // Two time-stamps at once are no copy of the original.
        Assert.Equal("signature_chain", (await CheckAsync(original, second, Content)).Error?.Code);

        // The first time-stamp changed in both files, inside a digest of its index: the second one tells.
        var part = CmsPieces.Attribute(CmsPieces.Of(first).Signers[0].Attributes[0]).Value[^40..^10];
        Assert.Equal("signature_timestamp", (await CheckAsync(Flip(first, part), Flip(second, part), Content)).Error?.Code);
    }

    [Fact]
    public async Task A_countersignature_and_a_signature_time_stamp_are_covered_too()
    {
        var original = WithCountersignature(SignedElsewhere.Stamp(SignedElsewhere.Cades(Content, detached: false, _signer), _service, Now));

        var copy = (await AddAsync(original, null, Material())).File!;

        AssertStamped(copy, Content);
        Assert.Equal(2, IndexOf(Assert.Single(StampsOf(copy))).Attributes.Count);
        Assert.True((await CheckAsync(original, copy, null)).IsSuccess);
    }

    [Fact]
    public async Task The_level_is_archival_only_with_everything_it_promises()
    {
        var stamped = SignedElsewhere.Stamp(SignedElsewhere.Cades(Content, detached: false, _signer), _service, Now);

        Assert.Equal("T", (await InspectAsync(stamped)).Ok().Signatures.Single().Level);
        Assert.Equal("E-A", (await InspectAsync((await AddAsync(stamped, null, Material())).File!)).Ok().Signatures.Single().Level);

        // Without the state of the signer's certificate the time-stamp proves the time and nothing more.
        Assert.Equal("T", (await InspectAsync((await AddAsync(stamped, null, CadesArchiveMaterial.None)).File!)).Ok().Signatures.Single().Level);

        // The signature alone, without a time-stamp of its own, is no archival form either.
        var bare = SignedElsewhere.Cades(Content, detached: false, _signer);
        Assert.Equal("BES", (await InspectAsync((await AddAsync(bare, null, Material())).File!)).Ok().Signatures.Single().Level);
    }

    [Fact]
    public async Task The_signing_path_takes_no_copy_for_the_file_it_was_made_of()
    {
        var original = SignedElsewhere.Cades(Content, detached: true, _signer);
        var copy = (await AddAsync(original, Content, Material())).File!;
        var evidence = new SignatureEvidence(SignatureFormat.CAdES, Content, copy, new ReadOnlyMemory<byte>?(original), Now.AddDays(-2), Now.AddMinutes(10), Now, "1234567899");

        Assert.Equal("signature_chain", Verifier().Verify(evidence).Error?.Code);
    }

    [Fact]
    public async Task A_changed_byte_is_found_wherever_it_is()
    {
        var original = SignedElsewhere.Cades(Content, detached: false, _signer);
        var material = Material();
        var copy = (await AddAsync(original, null, material)).File!;
        var signature = CmsPieces.Of(original).Signers[0].Fields[5];

        // Changed in the copy alone: it is no copy.
        Assert.Equal("signature_chain", (await CheckAsync(original, Flip(copy, signature), null)).Error?.Code);
        Assert.Equal("signature_chain", (await CheckAsync(original, Flip(copy, Content), null)).Error?.Code);
        Assert.Equal("signature_chain", (await CheckAsync(original, Flip(copy, _signer.RawData), null)).Error?.Code);

        // Changed in both: the time-stamp does not match, or the signed digest of the data.
        Assert.Equal("signature_timestamp", (await CheckAsync(Flip(original, signature), Flip(copy, signature), null)).Error?.Code);
        Assert.Equal("signature_timestamp", (await CheckAsync(Flip(original, _signer.RawData), Flip(copy, _signer.RawData), null)).Error?.Code);
        Assert.Equal("signature_document_mismatch", (await CheckAsync(Flip(original, Content), Flip(copy, Content), null)).Error?.Code);

        // What was added is held by the index.
        Assert.Equal("signature_timestamp", (await CheckAsync(original, Flip(copy, material.OcspAnswers[0]), null)).Error?.Code);
        Assert.Equal("signature_timestamp", (await CheckAsync(original, Flip(copy, material.RevocationLists[0]), null)).Error?.Code);
    }

    [Fact]
    public async Task An_index_must_name_only_what_the_file_holds()
    {
        var original = SignedElsewhere.Cades(Content, detached: true, _signer);
        var copy = (await AddAsync(original, Content, Material())).File!;

        var pieces = CmsPieces.Of(copy);
        pieces.Certificates.RemoveAll(c => c.AsSpan().SequenceEqual(_authority.Root.RawData));
        Assert.Equal("signature_timestamp", (await CheckAsync(original, pieces.Write(), Content)).Error?.Code);

        // What the index does not name is not protected, so a copy may not hold it.
        using var other = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), Now.AddDays(-1), Now.AddYears(1));
        pieces = CmsPieces.Of(copy);
        pieces.Certificates.Add(other.RawData);
        Assert.Equal("signature_timestamp", (await CheckAsync(original, pieces.Write(), Content)).Error?.Code);
    }

    [Fact]
    public async Task Moved_or_encoded_anew_the_attributes_are_not_the_same()
    {
        var original = WithCountersignature(SignedElsewhere.Stamp(SignedElsewhere.Cades(Content, detached: false, _signer), _service, Now));
        var copy = (await AddAsync(original, null, Material())).File!;

        var pieces = CmsPieces.Of(copy);
        pieces.Signers[0].Attributes.Reverse();
        Assert.Equal("signature_chain", (await CheckAsync(original, pieces.Write(), null)).Error?.Code);

        // The same attribute with a longer form of its length.
        pieces = CmsPieces.Of(copy);
        var place = pieces.Signers[0].Attributes.FindIndex(static a => CmsPieces.Attribute(a).Oid != ArchiveStampOid);
        var content = new AsnReader(pieces.Signers[0].Attributes[place], AsnEncodingRules.BER).PeekContentBytes().ToArray();
        pieces.Signers[0].Attributes[place] = [0x30, 0x83, (byte)(content.Length >> 16), (byte)(content.Length >> 8), (byte)content.Length, .. content];
        Assert.Equal("signature_chain", (await CheckAsync(original, pieces.Write(), null)).Error?.Code);
    }

    [Fact]
    public async Task A_time_stamp_of_another_file_or_service_is_refused()
    {
        var original = SignedElsewhere.Cades(Content, detached: true, _signer);
        var other = (await AddAsync(SignedElsewhere.Cades(Content, detached: true, _signer), Content, Material())).File!;
        var pieces = CmsPieces.Of(original);
        pieces.Signers[0].Attributes.Add(CmsPieces.Of(other).Signers[0].Attributes[0]);
        Assert.Equal("signature_timestamp", (await CheckAsync(original, pieces.Write(), Content)).Error?.Code);

        using var stranger = new TestAuthority("Інший ЦСК");
        using var service = TimeStamps.Service(stranger, Now);
        var foreign = (await AddAsync(original, Content, Material(), service)).File!;
        Assert.Equal("signature_timestamp_untrusted", (await CheckAsync(original, foreign, Content)).Error?.Code);

        // A certificate of another purpose stamps nothing.
        var wrong = (await AddAsync(original, Content, Material(), _signer)).File!;
        Assert.Equal("signature_timestamp", (await CheckAsync(original, wrong, Content)).Error?.Code);
    }

    [Fact]
    public async Task A_file_that_cannot_get_a_time_stamp_says_why()
    {
        var detached = SignedElsewhere.Cades(Content, detached: true, _signer);

        Assert.Equal(CadesArchiveRefusal.Unreadable, (await AddAsync([1, 2, 3], null, Material())).Refusal);
        Assert.Equal(CadesArchiveRefusal.Unreadable, (await AddAsync([.. detached, 0], Content, Material())).Refusal);
        Assert.Equal(CadesArchiveRefusal.DocumentMissing, (await AddAsync(detached, null, Material())).Refusal);
        Assert.Equal(CadesArchiveRefusal.OtherDocument, (await AddAsync(detached, [1, 2, 3], Material())).Refusal);
        Assert.Equal(CadesArchiveRefusal.MaterialInvalid, (await AddAsync(detached, Content, new CadesArchiveMaterial([[1, 2, 3]], [], []))).Refusal);
        Assert.Equal(CadesArchiveRefusal.MaterialInvalid, (await AddAsync(detached, Content, new CadesArchiveMaterial([], [], [[1, 2, 3]]))).Refusal);

        var older = new SignedCms();
        older.Decode(detached);
        older.SignerInfos[0].AddUnsignedAttribute(new AsnEncodedData("1.2.840.113549.1.9.16.2.48", TimeStamps.Token(Content, _service, Now)));
        Assert.Equal(CadesArchiveRefusal.OlderForm, (await AddAsync(older.Encode(), Content, Material())).Refusal);

        var none = await CadesArchiveStamp.AddAsync(detached, Content, Material(), ArchiveDigest.Sha2(Sha256Oid)!, static (_, _) => Task.FromResult<byte[]?>(null), TestContext.Current.CancellationToken);
        Assert.Equal(CadesArchiveRefusal.StampUnavailable, none.Refusal);
        var another = await CadesArchiveStamp.AddAsync(
            detached,
            Content,
            Material(),
            ArchiveDigest.Sha2(Sha256Oid)!,
            (_, _) => Task.FromResult<byte[]?>(TimeStamps.Token(Content, _service, Now)),
            TestContext.Current.CancellationToken);
        Assert.Equal(CadesArchiveRefusal.StampInvalid, another.Refusal);
    }

    [Fact]
    public async Task What_the_file_has_already_is_not_added_twice()
    {
        var original = SignedElsewhere.Cades(Content, detached: true, _signer);
        var material = Material();
        var first = (await AddAsync(original, Content, material)).File!;

        var again = (await AddAsync(first, Content, material with { Certificates = [_signer.RawData, _authority.Root.RawData, _authority.Root.RawData] })).Addition!;

        Assert.False(again.IsVersionRaised);
        Assert.Empty(again.DigestAlgorithms);
        Assert.Empty(again.Certificates);
        Assert.Empty(again.RevocationData);
        Assert.Equal(ArchiveStampOid, Assert.Single(Assert.Single(again.Attributes)).Oid);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task A_real_signature_keeps_every_byte_of_its_own(string name)
    {
        if (name.Length == 0)
        {
            Required.SkipWithoutSigningSamples("signed", "No signed samples: see docs/signing-samples.md.");
            return;
        }

        var signed = await File.ReadAllBytesAsync(Path.Combine(SampleFolder(), name), TestContext.Current.CancellationToken);
        var document = await File.ReadAllBytesAsync(Path.Combine(SampleFolder(), "..", "sample.txt"), TestContext.Current.CancellationToken);

        // The library of the national algorithms is not needed: the time-stamp and its index are of SHA-256.
        var result = await AddAsync(signed, document, Material());

        Assert.Null(result.Refusal);
        AssertStamped(result.File!, document);
        Assert.NotNull(CmsAddition.Between(signed, result.File!));
        var before = CmsPieces.Of(signed);
        var after = CmsPieces.Of(result.File!);
        Assert.Equal(before.Signers.Select(static s => s.Fields), after.Signers.Select(static s => s.Fields));
        Assert.All(before.Signers.Zip(after.Signers), static pair => Assert.Equal(pair.First.Attributes, pair.Second.Attributes.Where(static a => CmsPieces.Attribute(a).Oid != ArchiveStampOid)));
    }

    /// <summary>
    /// The folder of the real signatures.
    /// </summary>
    /// <returns>The path.</returns>
    private static string SampleFolder() => Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures", "signed");

    /// <summary>
    /// Changes the last byte of a part of a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="part">The part, which must be there.</param>
    /// <returns>The changed file.</returns>
    private static byte[] Flip(byte[] file, byte[] part)
    {
        var at = file.AsSpan().IndexOf(part);
        Assert.True(at >= 0, "The part is not in the file.");
        byte[] changed = [.. file];
        changed[at + part.Length - 1] ^= 1;
        return changed;
    }

    /// <summary>
    /// The tokens of the archive time-stamps of the first signer, the earlier one first.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The tokens.</returns>
    private static List<byte[]> StampsOf(byte[] file) => StampsOf(CmsPieces.Of(file).Signers[0].Attributes);

    /// <summary>
    /// The tokens of the archive time-stamps among attributes: the later one names more.
    /// </summary>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The tokens.</returns>
    private static List<byte[]> StampsOf(List<byte[]> attributes)
        => [.. attributes.Select(CmsPieces.Attribute).Where(static a => a.Oid == ArchiveStampOid).Select(static a => a.Value).OrderBy(static t => IndexOf(t).Attributes.Count)];

    /// <summary>
    /// Reads the index of a token by the decoder of .NET.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The three lists and the encoding.</returns>
    private static (List<string> Certificates, List<string> Revocation, List<string> Attributes, byte[] Encoded) IndexOf(byte[] token)
    {
        var cms = new SignedCms();
        cms.Decode(token);
        var encoded = cms.SignerInfos[0].UnsignedAttributes.Cast<CryptographicAttributeObject>().Single(static a => a.Oid.Value == HashIndexOid).Values[0].RawData;
        var index = new AsnReader(encoded, AsnEncodingRules.DER).ReadSequence();
        Assert.Equal(Sha256Oid, index.ReadSequence().ReadObjectIdentifier());
        List<string> Read()
        {
            var digests = new List<string>();
            var list = index.ReadSequence();
            while (list.HasData)
            {
                digests.Add(Convert.ToHexString(list.ReadOctetString()));
            }

            return digests;
        }

        return (Read(), Read(), Read(), encoded);
    }

    /// <summary>
    /// Computes the newest archive time-stamp of every signer again, piece by piece as ETSI EN 319 122-1 §5.5.3 lists them.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="data">The signed data.</param>
    private static void AssertStamped(byte[] file, byte[] data)
    {
        static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        var pieces = CmsPieces.Of(file);
        var contentType = new AsnReader(pieces.Head[2], AsnEncodingRules.BER).ReadSequence().ReadEncodedValue().ToArray();
        foreach (var (fields, attributes) in pieces.Signers)
        {
            var newest = StampsOf(attributes)[^1];
            var index = IndexOf(newest);
            Assert.Equal(pieces.Certificates.Select(Digest), index.Certificates);
            Assert.Equal(pieces.Revocation.Select(Digest), index.Revocation);
            Assert.Equal(
                attributes.Select(CmsPieces.Attribute).Where(a => !a.Value.AsSpan().SequenceEqual(newest)).Select(static a => Digest([.. a.Type, .. a.Value])),
                index.Attributes);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(contentType);
            hash.AppendData(SHA256.HashData(data));
            fields.ForEach(hash.AppendData);
            hash.AppendData(index.Encoded);

            var cms = new SignedCms();
            cms.Decode(newest);
            cms.CheckSignature(verifySignatureOnly: true);
            Assert.True(Rfc3161TimestampTokenInfo.TryDecode(cms.ContentInfo.Content, out var info, out _));
            Assert.Equal(hash.GetHashAndReset(), info.GetMessageHash().ToArray());
        }
    }

    /// <summary>
    /// Puts a countersignature on the first signature.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The file with it.</returns>
    private byte[] WithCountersignature(byte[] file)
    {
        var cms = new SignedCms();
        cms.Decode(file);
        cms.SignerInfos[0].ComputeCounterSignature(new CmsSigner(_signer) { DigestAlgorithm = new Oid(Sha256Oid), IncludeOption = X509IncludeOption.None });
        return cms.Encode();
    }

    /// <summary>
    /// The validation data of the signer's certificate: the authority, a revocation list and an OCSP answer.
    /// </summary>
    /// <returns>The data.</returns>
    private CadesArchiveMaterial Material() => new(
        [_authority.Root.RawData],
        [StatusFixture.List(_authority, Now, Now.AddDays(1))],
        [StatusFixture.Basic(_authority, _authority.Root, _signer, Now)]);

    /// <summary>
    /// Adds archive time-stamps of SHA-256.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="document">The document of a detached signature.</param>
    /// <param name="material">The validation data to add.</param>
    /// <param name="service">The time-stamping service (the trusted one by default).</param>
    /// <returns>The result.</returns>
    private Task<CadesArchiveResult> AddAsync(byte[] file, byte[]? document, CadesArchiveMaterial material, X509Certificate2? service = null)
        => CadesArchiveStamp.AddAsync(
            file,
            document is null ? null : new ReadOnlyMemory<byte>?(document),
            material,
            ArchiveDigest.Sha2(Sha256Oid)!,
            (imprint, _) => Task.FromResult<byte[]?>(TimeStamps.Stamp(imprint, Sha256Oid, [1, 2, 3], service ?? _service, Now)),
            TestContext.Current.CancellationToken);

    /// <summary>
    /// The verifier of a server without the library of the national algorithms.
    /// </summary>
    /// <returns>The verifier.</returns>
    private DocumentSignatureVerifier Verifier() => new(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);

    /// <summary>
    /// Checks a long-term copy.
    /// </summary>
    /// <param name="original">The original.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="document">The document of a detached signature.</param>
    /// <returns>The outcome.</returns>
    private Task<Result<CadesCopy>> CheckAsync(byte[] original, byte[] copy, byte[]? document)
        => Verifier().CheckCopyAsync(new CadesCopyEvidence(original, copy, document is null ? null : new ReadOnlyMemory<byte>?(document)), TestContext.Current.CancellationToken);

    /// <summary>
    /// Inspects a file signed elsewhere.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>What it holds.</returns>
    private Task<Result<InspectedContainer>> InspectAsync(byte[] file)
        => Verifier().InspectAsync(new SignedContainer("contract.txt.p7s", file, null, Now), TestContext.Current.CancellationToken);
}
