using System.Security.Cryptography;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The hash trees of the evidence records (RFC 4998 §4.2, §4.3, §5.2). A case is one group of data objects, so its tree is one
/// list: the distinct digests of its objects in binary ascending order, whose concatenation is hashed into the root. The
/// order of the files changes nothing.
/// </summary>
internal static class EvidenceTree
{
    /// <summary>
    /// Builds the reduced hash tree of a group of objects.
    /// </summary>
    /// <param name="digests">The digests of the objects.</param>
    /// <returns>The tree: one sorted list, or none for a single object, whose digest is stamped itself.</returns>
    public static IReadOnlyList<IReadOnlyList<byte[]>> Build(IEnumerable<byte[]> digests)
    {
        var leaves = Sort(digests);
        return leaves.Count switch
        {
            0 => throw new ArgumentException("A hash tree covers at least one object.", nameof(digests)),
            1 => [],
            _ => [leaves],
        };
    }

    /// <summary>
    /// Computes the root of a reduced hash tree: each list is sorted, concatenated and hashed, and the result joins the next
    /// list.
    /// </summary>
    /// <param name="digest">The digest of the tree.</param>
    /// <param name="tree">The lists; at least one.</param>
    /// <returns>The root, which the time-stamp holds as its imprint.</returns>
    public static byte[] RootOf(EvidenceDigest digest, IReadOnlyList<IReadOnlyList<byte[]>> tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        byte[]? result = null;
        foreach (var list in tree)
        {
            var hashes = Sort(result is null ? list : [.. list, result]);
            using var hash = IncrementalHash.CreateHash(EvidenceDigests.NameOf(digest));
            foreach (var value in hashes)
            {
                hash.AppendData(value);
            }

            result = hash.GetHashAndReset();
        }

        return result ?? throw new ArgumentException("A reduced hash tree holds at least one list.", nameof(tree));
    }

    /// <summary>
    /// The imprint a stamp of a group holds.
    /// </summary>
    /// <param name="digest">The digest of the tree.</param>
    /// <param name="digests">The digests of the objects.</param>
    /// <returns>The root of their tree, or the digest of the only one.</returns>
    public static byte[] ImprintOf(EvidenceDigest digest, IReadOnlyCollection<byte[]> digests)
        => Build(digests) is { Count: > 0 } tree ? RootOf(digest, tree) : digests.First();

    /// <summary>
    /// The digest an object has in the tree of a renewed chain (RFC 4998 §5.2): of its digest followed by the digest of every
    /// chain before, both computed anew.
    /// </summary>
    /// <param name="digest">The digest of the new chain.</param>
    /// <param name="objectDigest">The digest of the object.</param>
    /// <param name="sequenceDigest">The digest of the encoded chains before.</param>
    /// <returns>The leaf of the new tree.</returns>
    public static byte[] RenewedLeaf(EvidenceDigest digest, byte[] objectDigest, byte[] sequenceDigest)
        => EvidenceDigests.Hash(digest, [.. objectDigest, .. sequenceDigest]);

    /// <summary>
    /// Whether two groups of digests are the same.
    /// </summary>
    /// <param name="left">The one group.</param>
    /// <param name="right">The other group.</param>
    /// <returns>Whether each holds what the other does.</returns>
    public static bool AreSame(IEnumerable<byte[]> left, IEnumerable<byte[]> right)
    {
        var one = Sort(left);
        var other = Sort(right);
        return one.Count == other.Count && one.Zip(other).All(static pair => pair.First.AsSpan().SequenceEqual(pair.Second));
    }

    /// <summary>
    /// Sorts digests in binary ascending order, each once.
    /// </summary>
    /// <param name="digests">The digests.</param>
    /// <returns>The sorted ones.</returns>
    private static List<byte[]> Sort(IEnumerable<byte[]> digests)
    {
        List<byte[]> sorted = [.. digests];
        sorted.Sort(static (left, right) => left.AsSpan().SequenceCompareTo(right));
        List<byte[]> distinct = new(sorted.Count);
        foreach (var value in sorted)
        {
            if (distinct.Count == 0 || !distinct[^1].AsSpan().SequenceEqual(value))
            {
                distinct.Add(value);
            }
        }

        return distinct;
    }
}
