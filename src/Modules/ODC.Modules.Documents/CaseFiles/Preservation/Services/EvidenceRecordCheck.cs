using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Verifies an evidence record against the digests of its objects (RFC 4998 §5.3): every hash tree, what every stamp covers,
/// its own signature and the order of time. Whether the trust list vouches for the authorities is asked apart
/// (<see cref="TimeStampTrust"/>).
/// </summary>
internal static class EvidenceRecordCheck
{
    /// <summary>
    /// Verifies a record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="digestsOf">Gives the digests of the objects by a digest algorithm.</param>
    /// <returns>The stamps verified, in the order of time, and the first problem, if there is one.</returns>
    public static (IReadOnlyList<EvidenceStampFound> Stamps, EvidenceProblem? Problem) Check(EvidenceRecord record, Func<EvidenceDigest, IReadOnlyCollection<byte[]>> digestsOf)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(digestsOf);
        List<EvidenceStampFound> stamps = [];
        for (var index = 0; index < record.Chains.Count; index++)
        {
            var chain = record.Chains[index];
            for (var position = 0; position < chain.Count; position++)
            {
                var stamp = chain[position];
                var isNewTree = position == 0;
                var covered = isNewTree
                    ? LeavesOf(record, index, digestsOf(stamp.Digest))
                    : [EvidenceDigests.Hash(stamp.Digest, chain[position - 1].Token)];
                if (ImprintOf(stamp, covered, isNewTree) is not { } imprint)
                {
                    return (stamps, isNewTree ? EvidenceProblem.FilesDiffer : EvidenceProblem.RecordDamaged);
                }

                if (TimeStampTokens.VerifyImprint(stamp.Token, EvidenceDigests.OidOf(stamp.Digest), imprint) is not { } verified)
                {
                    return (stamps, EvidenceProblem.StampInvalid);
                }

                if (stamps.Count > 0 && verified.At < stamps[^1].Stamp.At)
                {
                    return (stamps, EvidenceProblem.RecordDamaged);
                }

                // Each stamp must have been renewed while its authority's certificate was in force.
                if (stamps.Count > 0 && verified.At > new DateTimeOffset(stamps[^1].Stamp.Authority.NotAfter))
                {
                    return (stamps, EvidenceProblem.RenewedTooLate);
                }

                stamps.Add(new EvidenceStampFound(stamp.Token, verified, stamp.Digest, isNewTree));
            }
        }

        return (stamps, null);
    }

    /// <summary>
    /// The leaves of the tree a chain begins with.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="index">The place of the chain.</param>
    /// <param name="digests">The digests of the objects.</param>
    /// <returns>The digests themselves, or, in a renewed chain, each with the chains before.</returns>
    private static IReadOnlyCollection<byte[]> LeavesOf(EvidenceRecord record, int index, IReadOnlyCollection<byte[]> digests)
    {
        if (index == 0)
        {
            return digests;
        }

        var digest = record.Chains[index][0].Digest;
        var before = EvidenceDigests.Hash(digest, EvidenceRecord.EncodeSequence(record.Chains.Take(index)));
        return [.. digests.Select(d => EvidenceTree.RenewedLeaf(digest, d, before))];
    }

    /// <summary>
    /// The imprint a stamp must hold.
    /// </summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="covered">The digests it covers.</param>
    /// <param name="isGroup">Whether its first list must hold these digests alone (RFC 4998 §4.3, a group of data objects), or
    /// may hold others beside.</param>
    /// <returns>The imprint, or <see langword="null"/> when its tree does not cover them.</returns>
    private static byte[]? ImprintOf(ArchiveTimeStamp stamp, IReadOnlyCollection<byte[]> covered, bool isGroup)
    {
        if (stamp.ReducedTree.Count == 0)
        {
            return covered.Count == 1 ? covered.First() : null;
        }

        var first = stamp.ReducedTree[0];
        var holds = isGroup ? EvidenceTree.AreSame(first, covered) : covered.All(c => first.Any(f => f.AsSpan().SequenceEqual(c)));
        return holds ? EvidenceTree.RootOf(stamp.Digest, stamp.ReducedTree) : null;
    }
}
