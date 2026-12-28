using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Checks that the metadata of an ASiC container holds nothing beside its signatures (review R3-C02). The entries' names are
/// told by <see cref="AsicEntries"/>; this looks into them: a signature file without a signature, a signatures file with other
/// text beside its signatures, a manifest of no signature or of files the container does not hold, a manifest of the package
/// with a text of its own would stand in the container under a trusted name while nobody signed them.
/// </summary>
internal static class AsicMetadata
{
    /// <summary>
    /// The SHA-2 digests of XML signatures and ASiC manifests, by algorithm URI.
    /// </summary>
    private static readonly Dictionary<string, Func<byte[], byte[]>> Sha2 = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmlenc#sha256"] = SHA256.HashData,
        ["http://www.w3.org/2001/04/xmldsig-more#sha384"] = SHA384.HashData,
        ["http://www.w3.org/2001/04/xmlenc#sha512"] = SHA512.HashData,
    };

    /// <summary>
    /// The SHA-2 digest an algorithm URI names.
    /// </summary>
    /// <param name="algorithm">The URI.</param>
    /// <returns>The digest, or <see langword="null"/> for another algorithm.</returns>
    public static Func<byte[], byte[]>? DigestOf(string algorithm) => Sha2.GetValueOrDefault(algorithm);

    /// <summary>
    /// Checks the metadata of a container whose signature files were read.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="cades">The CAdES signature files, by name.</param>
    /// <param name="xades">The XAdES signatures files.</param>
    /// <param name="added">The file of the new CAdES signature, or <see langword="null"/> when the new one is XAdES.</param>
    /// <param name="holdsManifests">Whether each CAdES signature signs a manifest (ASiC-E), else the only file itself (ASiC-S).</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>What is wrong, and the manifests of the signatures.</returns>
    /// <exception cref="XadesLimitException">The XML goes beyond a limit.</exception>
    public static (AsicFault Fault, IReadOnlyList<AsicManifest> Manifests) Check(
        IReadOnlyDictionary<string, byte[]> entries,
        IReadOnlyDictionary<string, SignedCms> cades,
        IReadOnlyList<XadesDocument> xades,
        string? added,
        bool holdsManifests,
        XadesBudget budget)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(cades);
        ArgumentNullException.ThrowIfNull(xades);
        if (cades.Any(c => c.Value.SignerInfos.Count == 0 || !IsWhole(entries[c.Key])) || !xades.All(static x => x.HoldsOnlySignatures()))
        {
            return (AsicFault.Foreign, []);
        }

        var data = entries.Where(static e => !AsicEntries.IsMeta(e.Key)).Select(static e => e.Key).ToList();
        if (!holdsManifests)
        {
            return (cades.Values.All(c => Holds(c, entries[data[0]])) ? AsicFault.None : AsicFault.Foreign, []);
        }

        var manifests = new List<AsicManifest>();
        foreach (var (_, bytes) in entries.Where(static e => AsicEntries.IsManifest(e.Key)))
        {
            if (AsicManifest.Read(bytes, entries, budget) is not { } manifest)
            {
                return (AsicFault.Unreadable, []);
            }

            manifests.Add(manifest);
        }

        // Each signature has one manifest, and every manifest speaks of what the container holds (audit SIG-07).
        if (manifests.DistinctBy(static m => m.Signature, StringComparer.Ordinal).Count() != manifests.Count
            || !manifests.TrueForAll(m => cades.ContainsKey(m.Signature) && Matches(m, entries, m.Signature == added, budget)))
        {
            return (AsicFault.Foreign, []);
        }

        foreach (var (name, cms) in cades)
        {
            if (manifests.Find(m => m.Signature == name) is not { } own)
            {
                return (name == added ? AsicFault.Unreadable : AsicFault.Foreign, []);
            }

            if (!Holds(cms, own.Bytes))
            {
                return (AsicFault.Foreign, []);
            }
        }

        return entries.TryGetValue(AsicEntries.PackageManifest, out var package) && !PackageManifest.IsSound(package, data, budget)
            ? (AsicFault.Foreign, [])
            : (AsicFault.None, manifests);
    }

    /// <summary>
    /// Whether a manifest names entries of the container, each once, by the digests they have. A national digest is left to the
    /// check of its signature, which the server or the provider's library made when it was added; and the digests the new
    /// signature's manifest gives of the signed files are told by that signature's own check, whose refusal says so. A file
    /// is the entry its URI stands for (<see cref="AsicReference.Entry"/>, review R3-D01: the library writes a name
    /// percent-encoded in the manifest and as it is in the container), and "once" is counted by that entry: two URIs that
    /// stand for one entry — its name as it is and percent-encoded — name it twice.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="entries">The entries.</param>
    /// <param name="isNew">Whether it is the new signature's.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="XadesLimitException">The work goes beyond a limit.</exception>
    private static bool Matches(AsicManifest manifest, IReadOnlyDictionary<string, byte[]> entries, bool isNew, XadesBudget budget)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in manifest.References)
        {
            budget.Step();
            if (reference.Entry is not { } entry || !seen.Add(entry) || !entries.TryGetValue(entry, out var content))
            {
                return false;
            }

            if ((isNew && !AsicEntries.IsMeta(entry)) || DigestOf(reference.Algorithm) is not { } digest)
            {
                continue;
            }

            if (!CryptographicOperations.FixedTimeEquals(digest(content), reference.Digest))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a signature file is one encoded value to its last byte: nothing follows it.
    /// </summary>
    /// <param name="cms">The file.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsWhole(byte[] cms) => AsnDecoder.TryReadEncodedValue(cms, AsnEncodingRules.BER, out _, out _, out _, out var consumed) && consumed == cms.Length;

    /// <summary>
    /// Whether a signature holds no other content than what it signs beside it (the provider's library writes none).
    /// </summary>
    /// <param name="cms">The signature.</param>
    /// <param name="signed">What it signs.</param>
    /// <returns>Whether it does.</returns>
    private static bool Holds(SignedCms cms, byte[] signed) => cms.ContentInfo.Content is not { Length: > 0 } content || content.AsSpan().SequenceEqual(signed);
}
