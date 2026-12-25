using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// An evidence record (RFC 4998 §3, the module with implicit tags) as the cabinet writes it: version 1, without crypto or
/// encryption information, since the objects are the files themselves. Each chain of archive time-stamps has one digest; a
/// new stamp of a chain covers the stamp before it, a new chain covers the objects and every chain before.
/// </summary>
/// <param name="chains">The chains in the order of time, none of them empty.</param>
internal sealed class EvidenceRecord(IReadOnlyList<IReadOnlyList<ArchiveTimeStamp>> chains)
{
    /// <summary>
    /// The tag of the digest of an archive time-stamp.
    /// </summary>
    private static readonly Asn1Tag DigestTag = new(TagClass.ContextSpecific, 0, isConstructed: true);

    /// <summary>
    /// The tag of the reduced hash tree of an archive time-stamp.
    /// </summary>
    private static readonly Asn1Tag TreeTag = new(TagClass.ContextSpecific, 2, isConstructed: true);

    /// <summary>
    /// Gets the chains.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<ArchiveTimeStamp>> Chains { get; } = chains;

    /// <summary>
    /// Gets the newest archive time-stamp.
    /// </summary>
    public ArchiveTimeStamp Newest => Chains[^1][^1];

    /// <summary>
    /// Encodes chains as the record holds them (<c>ArchiveTimeStampSequence</c>): what the digest of a new chain covers.
    /// </summary>
    /// <param name="chains">The chains.</param>
    /// <returns>The encoding (DER).</returns>
    public static byte[] EncodeSequence(IEnumerable<IReadOnlyList<ArchiveTimeStamp>> chains)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        WriteSequence(writer, chains);
        return writer.Encode();
    }

    /// <summary>
    /// Reads a record.
    /// </summary>
    /// <param name="encoded">The encoding (DER).</param>
    /// <param name="record">The record.</param>
    /// <returns>Whether it is one the cabinet writes.</returns>
    public static bool TryDecode(ReadOnlyMemory<byte> encoded, [NotNullWhen(true)] out EvidenceRecord? record)
    {
        record = null;
        try
        {
            var outer = new AsnReader(encoded, AsnEncodingRules.DER);
            var body = outer.ReadSequence();
            outer.ThrowIfNotEmpty();
            if (!body.TryReadInt32(out var version) || version != 1)
            {
                return false;
            }

            _ = body.ReadSequence();
            var sequence = body.ReadSequence();
            body.ThrowIfNotEmpty();
            List<IReadOnlyList<ArchiveTimeStamp>> chains = [];
            while (sequence.HasData)
            {
                if (ReadChain(sequence.ReadSequence()) is not { } chain)
                {
                    return false;
                }

                chains.Add(chain);
            }

            record = chains.Count == 0 ? null : new EvidenceRecord(chains);
            return record is not null;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>
    /// The record with another stamp in its newest chain, which covers the stamp before.
    /// </summary>
    /// <param name="stamp">The stamp.</param>
    /// <returns>The renewed record.</returns>
    public EvidenceRecord WithStamp(ArchiveTimeStamp stamp) => new([.. Chains.SkipLast(1), [.. Chains[^1], stamp]]);

    /// <summary>
    /// The record with a new chain, which covers the objects and the chains before.
    /// </summary>
    /// <param name="stamp">The first stamp of the chain.</param>
    /// <returns>The renewed record.</returns>
    public EvidenceRecord WithChain(ArchiveTimeStamp stamp) => new([.. Chains, [stamp]]);

    /// <summary>
    /// Encodes the record.
    /// </summary>
    /// <returns>The encoding (DER).</returns>
    public byte[] Encode()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence())
            {
                foreach (var digest in Chains.Select(static c => c[0].Digest).Distinct())
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(EvidenceDigests.OidOf(digest));
                    }
                }
            }

            WriteSequence(writer, Chains);
        }

        return writer.Encode();
    }

    /// <summary>
    /// Writes chains.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="chains">The chains.</param>
    private static void WriteSequence(AsnWriter writer, IEnumerable<IReadOnlyList<ArchiveTimeStamp>> chains)
    {
        using (writer.PushSequence())
        {
            foreach (var chain in chains)
            {
                using (writer.PushSequence())
                {
                    foreach (var stamp in chain)
                    {
                        WriteStamp(writer, stamp);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Writes an archive time-stamp.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="stamp">The stamp.</param>
    private static void WriteStamp(AsnWriter writer, ArchiveTimeStamp stamp)
    {
        using (writer.PushSequence())
        {
            using (writer.PushSequence(DigestTag))
            {
                writer.WriteObjectIdentifier(EvidenceDigests.OidOf(stamp.Digest));
            }

            if (stamp.ReducedTree.Count > 0)
            {
                using (writer.PushSequence(TreeTag))
                {
                    foreach (var list in stamp.ReducedTree)
                    {
                        using (writer.PushSequence())
                        {
                            foreach (var value in list)
                            {
                                writer.WriteOctetString(value);
                            }
                        }
                    }
                }
            }

            writer.WriteEncodedValue(stamp.Token);
        }
    }

    /// <summary>
    /// Reads a chain.
    /// </summary>
    /// <param name="reader">What the chain holds.</param>
    /// <returns>The stamps, or <see langword="null"/> when they are none or not of one digest.</returns>
    private static List<ArchiveTimeStamp>? ReadChain(AsnReader reader)
    {
        List<ArchiveTimeStamp> stamps = [];
        while (reader.HasData)
        {
            if (ReadStamp(reader.ReadSequence()) is not { } stamp || (stamps.Count > 0 && stamps[0].Digest != stamp.Digest))
            {
                return null;
            }

            stamps.Add(stamp);
        }

        return stamps.Count == 0 ? null : stamps;
    }

    /// <summary>
    /// Reads an archive time-stamp.
    /// </summary>
    /// <param name="reader">What the stamp holds.</param>
    /// <returns>The stamp, or <see langword="null"/> when its digest is not known.</returns>
    private static ArchiveTimeStamp? ReadStamp(AsnReader reader)
    {
        var algorithm = reader.ReadSequence(DigestTag);
        if (EvidenceDigests.Of(algorithm.ReadObjectIdentifier()) is not { } digest)
        {
            return null;
        }

        algorithm.ThrowIfNotEmpty();
        List<IReadOnlyList<byte[]>> tree = [];
        if (reader.PeekTag().HasSameClassAndValue(TreeTag))
        {
            var lists = reader.ReadSequence(TreeTag);
            while (lists.HasData)
            {
                var values = lists.ReadSequence();
                List<byte[]> list = [];
                while (values.HasData)
                {
                    list.Add(values.ReadOctetString());
                }

                if (list.Count == 0)
                {
                    return null;
                }

                tree.Add(list);
            }
        }

        var token = reader.ReadEncodedValue().ToArray();
        reader.ThrowIfNotEmpty();
        return new ArchiveTimeStamp(digest, tree, token);
    }
}
