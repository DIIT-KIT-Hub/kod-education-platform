namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The proof that one CMS file is another one with something added: every value of the earlier file stands in the later one byte
/// for byte and in the same order, and whatever else the later one holds is listed here. Two things of the wrappers may differ: the
/// octets of their lengths, and the version of the signed data, which the standard prescribes by what the file holds (it is
/// covered by no signature and no time-stamp).
/// </summary>
/// <param name="After">The later file.</param>
/// <param name="IsVersionRaised">Whether the version became that of revocation entries of another format than a list.</param>
/// <param name="DigestAlgorithms">The digest algorithms added.</param>
/// <param name="Certificates">The certificates added.</param>
/// <param name="RevocationData">The revocation entries added.</param>
/// <param name="Attributes">The unsigned attributes added to each signer, in the order of the signers.</param>
internal sealed record CmsAddition(
    CmsLayout After,
    bool IsVersionRaised,
    IReadOnlyList<BerValue> DigestAlgorithms,
    IReadOnlyList<BerValue> Certificates,
    IReadOnlyList<BerValue> RevocationData,
    IReadOnlyList<IReadOnlyList<CmsAttribute>> Attributes)
{
    /// <summary>
    /// Compares two files.
    /// </summary>
    /// <param name="before">The earlier file.</param>
    /// <param name="after">The later file.</param>
    /// <returns>What was added, or <see langword="null"/> when a file cannot be read or anything of the earlier one is missing,
    /// changed or moved.</returns>
    public static CmsAddition? Between(ReadOnlyMemory<byte> before, ReadOnlyMemory<byte> after)
    {
        if (CmsLayout.Read(before) is not { HasTrailingData: false } was || CmsLayout.Read(after) is not { HasTrailingData: false } now
            || was.Signers.Count != now.Signers.Count
            || !Same(was.ContentType, now.ContentType)
            || !Same(was.Encapsulated, now.Encapsulated)
            || AddedTo(was.DigestAlgorithms, now.DigestAlgorithms, static v => v) is not { } digestAlgorithms
            || AddedTo(was.Certificates, now.Certificates, static v => v) is not { } certificates
            || AddedTo(was.RevocationData, now.RevocationData, static v => v) is not { } revocationData)
        {
            return null;
        }

        var isRaised = !Same(was.Version, now.Version);
        if (isRaised && !(now.VersionNumber() == CmsLayout.OtherRevocationVersion && was.VersionNumber() < CmsLayout.OtherRevocationVersion && revocationData.Exists(CmsLayout.IsOtherRevocation)))
        {
            return null;
        }

        var attributes = new List<IReadOnlyList<CmsAttribute>>();
        foreach (var (earlier, later) in was.Signers.Zip(now.Signers))
        {
            if (!earlier.Signed.Zip(later.Signed).All(static f => Same(f.First, f.Second))
                || AddedTo(earlier.Attributes, later.Attributes, static a => a.Encoded) is not { } added)
            {
                return null;
            }

            attributes.Add(added);
        }

        return new CmsAddition(now, isRaised, digestAlgorithms, certificates, revocationData, attributes);
    }

    /// <summary>
    /// Whether two values are the same bytes.
    /// </summary>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    /// <returns>Whether they are.</returns>
    private static bool Same(BerValue first, BerValue second) => first.Encoded.Span.SequenceEqual(second.Encoded.Span);

    /// <summary>
    /// What a set has beside every element of an earlier one, which must follow one another in it as they did.
    /// </summary>
    /// <typeparam name="T">The kind of the elements.</typeparam>
    /// <param name="earlier">The earlier elements.</param>
    /// <param name="now">The elements now.</param>
    /// <param name="valueOf">The encoding of an element.</param>
    /// <returns>The new elements, or <see langword="null"/> when an earlier one is missing.</returns>
    private static List<T>? AddedTo<T>(IReadOnlyList<T> earlier, IReadOnlyList<T> now, Func<T, BerValue> valueOf)
    {
        var added = new List<T>();
        var next = 0;
        foreach (var element in now)
        {
            if (next < earlier.Count && Same(valueOf(earlier[next]), valueOf(element)))
            {
                next++;
            }
            else
            {
                added.Add(element);
            }
        }

        return next == earlier.Count ? added : null;
    }
}
