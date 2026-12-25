using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The evidence records themselves (RFC 4998): the hash trees, the encoding, the renewals and what a verification refuses.
/// </summary>
public sealed class EvidenceRecordTests : IDisposable
{
    /// <summary>
    /// The moment of the first stamp.
    /// </summary>
    private static readonly DateTimeOffset Start = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The objects of the tests.
    /// </summary>
    private static readonly byte[][] Objects = ["один"u8.ToArray(), "два"u8.ToArray(), "три"u8.ToArray()];

    /// <summary>
    /// The authority of the stamps.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The certificate of the time-stamping service.
    /// </summary>
    private readonly X509Certificate2 _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvidenceRecordTests"/> class.
    /// </summary>
    public EvidenceRecordTests() => _service = TimeStamps.Service(_authority, Start);

    /// <inheritdoc />
    public void Dispose()
    {
        _service.Dispose();
        _authority.Dispose();
    }

    [Fact]
    public void The_root_hashes_the_sorted_distinct_digests_whatever_their_order()
    {
        byte[] low = [0x01, .. new byte[31]];
        byte[] middle = [0x7F, .. new byte[31]];
        byte[] high = [0x80, .. new byte[31]];
        var expected = SHA256.HashData([.. low, .. middle, .. high]);

        Assert.Equal(expected, EvidenceTree.ImprintOf(EvidenceDigest.Sha256, [high, low, middle]));
        Assert.Equal(expected, EvidenceTree.ImprintOf(EvidenceDigest.Sha256, [low, middle, high, low]));
        Assert.Equal(new[] { low, middle, high }, Assert.Single(EvidenceTree.Build([middle, high, low])));
    }

    [Fact]
    public void A_single_object_is_stamped_without_a_tree()
    {
        var digest = SHA256.HashData(Objects[0]);

        Assert.Empty(EvidenceTree.Build([digest]));
        Assert.Equal(digest, EvidenceTree.ImprintOf(EvidenceDigest.Sha256, [digest]));
    }

    [Fact]
    public void A_reduced_tree_of_several_lists_joins_each_result_to_the_next_list()
    {
        byte[] first = [0x11, .. new byte[31]];
        byte[] second = [0x22, .. new byte[31]];
        var neighbour = new byte[32];
        var below = SHA256.HashData([.. first, .. second]);

        // Nothing but zeros sorts before the result of the list below.
        Assert.Equal(SHA256.HashData([.. neighbour, .. below]), EvidenceTree.RootOf(EvidenceDigest.Sha256, [[second, first], [neighbour]]));
    }

    [Fact]
    public void A_record_is_read_back_as_it_was_written()
    {
        var encoded = Renewed(First()).Encode();

        Assert.True(EvidenceRecord.TryDecode(encoded, out var read));
        Assert.Equal(2, Assert.Single(read.Chains).Count);
        Assert.Equal(encoded, read.Encode());

        var body = new AsnReader(encoded, AsnEncodingRules.DER).ReadSequence();
        Assert.True(body.TryReadInt32(out var version));
        Assert.Equal(1, version);
        Assert.Equal("2.16.840.1.101.3.4.2.1", body.ReadSequence().ReadSequence().ReadObjectIdentifier());
        var stamp = body.ReadSequence().ReadSequence().ReadSequence();
        Assert.Equal(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true), stamp.PeekTag());
        _ = stamp.ReadEncodedValue();
        Assert.Equal(new Asn1Tag(TagClass.ContextSpecific, 2, isConstructed: true), stamp.PeekTag());
        _ = stamp.ReadEncodedValue();
        Assert.Equal(read.Chains[0][0].Token, stamp.ReadEncodedValue().ToArray());
        Assert.False(stamp.HasData);
    }

    [Fact]
    public void Bytes_that_are_no_record_are_refused()
    {
        var encoded = First().Encode();

        Assert.False(EvidenceRecord.TryDecode(ReadOnlyMemory<byte>.Empty, out _));
        Assert.False(EvidenceRecord.TryDecode(encoded.AsMemory(0, encoded.Length - 1), out _));
        Assert.False(EvidenceRecord.TryDecode((byte[])[.. encoded, 0], out _));
    }

    [Fact]
    public void A_record_with_both_kinds_of_renewal_verifies()
    {
        var record = Rehashed(Renewed(First()), EvidenceDigest.Sha512);

        var (stamps, problem) = EvidenceRecordCheck.Check(record, Digests);

        Assert.Null(problem);
        Assert.Equal([true, false, true], stamps.Select(static s => s.IsNewTree));
        Assert.Equal([Start, Start.AddDays(30), Start.AddDays(60)], stamps.Select(static s => s.Stamp.At));
        Assert.Equal(2, record.Chains.Count);
    }

    [Fact]
    public void A_changed_object_an_extra_one_or_a_lost_one_is_found()
    {
        var record = First();

        Assert.Equal(EvidenceProblem.FilesDiffer, EvidenceRecordCheck.Check(record, d => [.. Digests(d).Skip(1), EvidenceDigests.Hash(d, "чотири"u8)]).Problem);
        Assert.Equal(EvidenceProblem.FilesDiffer, EvidenceRecordCheck.Check(record, d => [.. Digests(d), EvidenceDigests.Hash(d, "чотири"u8)]).Problem);
        Assert.Equal(EvidenceProblem.FilesDiffer, EvidenceRecordCheck.Check(record, d => [.. Digests(d).Skip(1)]).Problem);
    }

    [Fact]
    public void A_renewal_that_covers_another_stamp_is_refused()
    {
        var first = First();
        var foreign = Stamp(EvidenceDigest.Sha256, SHA256.HashData("інша позначка"u8), Start.AddDays(30));

        Assert.Equal(EvidenceProblem.StampInvalid, EvidenceRecordCheck.Check(first.WithStamp(new ArchiveTimeStamp(EvidenceDigest.Sha256, [], foreign)), Digests).Problem);
    }

    [Fact]
    public void A_new_tree_must_cover_the_chains_before_it()
    {
        var first = First();
        var plain = Digests(EvidenceDigest.Sha512);
        var token = Stamp(EvidenceDigest.Sha512, EvidenceTree.ImprintOf(EvidenceDigest.Sha512, plain), Start.AddDays(30));

        var record = first.WithChain(new ArchiveTimeStamp(EvidenceDigest.Sha512, EvidenceTree.Build(plain), token));

        Assert.Equal(EvidenceProblem.FilesDiffer, EvidenceRecordCheck.Check(record, Digests).Problem);
    }

    [Fact]
    public void Stamps_out_of_order_or_renewed_too_late_are_told()
    {
        Assert.Equal(EvidenceProblem.RecordDamaged, EvidenceRecordCheck.Check(Renewed(First(), Start.AddDays(-1)), Digests).Problem);

        using var next = TimeStamps.Service(_authority, Start.AddYears(2));
        Assert.Equal(EvidenceProblem.RenewedTooLate, EvidenceRecordCheck.Check(Renewed(First(), Start.AddYears(2), next), Digests).Problem);
    }

    [Fact]
    public void A_renewal_comes_before_the_certificate_ends_or_after_the_longest_age()
    {
        var options = new PreservationOptions { RenewBeforeDays = 90, RenewAfterDays = 730 };

        Assert.Equal(Start.AddDays(275), EvidenceSchedule.RenewAt(options, Start, Start.AddDays(365)));
        Assert.Equal(Start.AddDays(730), EvidenceSchedule.RenewAt(options, Start, Start.AddDays(3000)));

        // A certificate that ends sooner than the settings ask for is not renewed in every round.
        Assert.Equal(Start.AddDays(30), EvidenceSchedule.RenewAt(options, Start, Start.AddDays(60)));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("ftp://tsa.example.com/", false)]
    [InlineData("http://127.0.0.1/tsp", false)]
    [InlineData("http://localhost/tsp", false)]
    [InlineData("http://user@tsa.example.com/tsp", false)]
    [InlineData("http://tsa.example.com/tsp", true)]
    [InlineData("https://tsa.example.com/tsp", true)]
    public void The_start_refuses_an_authority_it_could_never_ask(string? address, bool isAccepted)
    {
        var settings = new PreservationSettings();

        Assert.Equal(isAccepted, settings.Validate(null, new PreservationOptions { Enabled = true, AuthorityUrl = address }).Succeeded);
        Assert.True(settings.Validate(null, new PreservationOptions { AuthorityUrl = address }).Succeeded);
    }

    /// <summary>
    /// The digests of the objects.
    /// </summary>
    /// <param name="digest">The digest's algorithm.</param>
    /// <returns>The digests.</returns>
    private static List<byte[]> Digests(EvidenceDigest digest) => [.. Objects.Select(o => EvidenceDigests.Hash(digest, o))];

    /// <summary>
    /// A token of the service.
    /// </summary>
    /// <param name="digest">The digest's algorithm.</param>
    /// <param name="imprint">The imprint.</param>
    /// <param name="at">The time.</param>
    /// <param name="service">The certificate of another service.</param>
    /// <returns>The token.</returns>
    private byte[] Stamp(EvidenceDigest digest, byte[] imprint, DateTimeOffset at, X509Certificate2? service = null)
        => TimeStamps.Stamp(imprint, EvidenceDigests.OidOf(digest), [0x40, 1], service ?? _service, at);

    /// <summary>
    /// A record of the objects with one stamp.
    /// </summary>
    /// <returns>The record.</returns>
    private EvidenceRecord First()
    {
        var leaves = Digests(EvidenceDigest.Sha256);
        var token = Stamp(EvidenceDigest.Sha256, EvidenceTree.ImprintOf(EvidenceDigest.Sha256, leaves), Start);
        return new EvidenceRecord([[new ArchiveTimeStamp(EvidenceDigest.Sha256, EvidenceTree.Build(leaves), token)]]);
    }

    /// <summary>
    /// A record with another stamp over its newest one.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="at">The time (a month after the first by default).</param>
    /// <param name="service">The certificate of another service.</param>
    /// <returns>The renewed record.</returns>
    private EvidenceRecord Renewed(EvidenceRecord record, DateTimeOffset? at = null, X509Certificate2? service = null)
    {
        var digest = record.Newest.Digest;
        var token = Stamp(digest, EvidenceDigests.Hash(digest, record.Newest.Token), at ?? Start.AddDays(30), service);
        return record.WithStamp(new ArchiveTimeStamp(digest, [], token));
    }

    /// <summary>
    /// A record with a new tree of a stronger digest, two months after the first stamp.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="digest">The digest.</param>
    /// <returns>The renewed record.</returns>
    private EvidenceRecord Rehashed(EvidenceRecord record, EvidenceDigest digest)
    {
        var before = EvidenceDigests.Hash(digest, EvidenceRecord.EncodeSequence(record.Chains));
        var leaves = Digests(digest).ConvertAll(d => EvidenceTree.RenewedLeaf(digest, d, before));
        var token = Stamp(digest, EvidenceTree.ImprintOf(digest, leaves), Start.AddDays(60));
        return record.WithChain(new ArchiveTimeStamp(digest, EvidenceTree.Build(leaves), token));
    }
}
