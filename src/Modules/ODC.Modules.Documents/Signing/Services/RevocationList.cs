using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A certificate revocation list (RFC 5280 §5).
/// </summary>
/// <param name="Encoding">The signed list.</param>
/// <param name="Issuer">The encoding of its issuer's name.</param>
/// <param name="ThisUpdate">When it was issued.</param>
/// <param name="NextUpdate">When the next one is due, if it says so.</param>
/// <param name="Revoked">The serial numbers it revokes.</param>
/// <param name="IsPartial">Whether it names only a part of what is revoked (a delta or a scoped list): it proves a
/// revocation, never its absence.</param>
internal sealed record RevocationList(SignedEncoding Encoding, byte[] Issuer, DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, IReadOnlySet<BigInteger> Revoked, bool IsPartial)
{
    /// <summary>
    /// The identifier of the delta indicator.
    /// </summary>
    private const string DeltaOid = "2.5.29.27";

    /// <summary>
    /// Reads a list.
    /// </summary>
    /// <param name="encoded">The list (DER or BER).</param>
    /// <returns>The list, or <see langword="null"/> when it is none.</returns>
    public static RevocationList? Read(ReadOnlyMemory<byte> encoded)
    {
        if (SignedEncoding.Read(encoded) is not { } signed)
        {
            return null;
        }

        try
        {
            var list = new AsnReader(signed.Signed, AsnEncodingRules.BER).ReadSequence();
            if (list.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
            {
                list.ReadInteger();
            }

            list.ReadSequence();
            var issuer = list.ReadEncodedValue().ToArray();
            var thisUpdate = ReadTime(list);
            DateTimeOffset? nextUpdate = list.HasData && IsTime(list.PeekTag()) ? ReadTime(list) : null;
            var revoked = new HashSet<BigInteger>();
            if (list.HasData && list.PeekTag() == Asn1Tag.Sequence)
            {
                var entries = list.ReadSequence();
                while (entries.HasData)
                {
                    revoked.Add(entries.ReadSequence().ReadInteger());
                }
            }

            return new RevocationList(signed, issuer, thisUpdate, nextUpdate, revoked, list.HasData && IsPartialBy(list));
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the list is of a certificate's issuer.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it is.</returns>
    public bool IsOfIssuerOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return certificate.IssuerName.RawData.AsSpan().SequenceEqual(Issuer);
    }

    /// <summary>
    /// Whether the list's extensions say it is a partial one: a delta, or any critical extension the server does not know
    /// (an issuing distribution point narrows the list to some certificates).
    /// </summary>
    /// <param name="list">The reader at the list's extensions.</param>
    /// <returns>Whether they do.</returns>
    /// <exception cref="AsnContentException">They are no extensions.</exception>
    private static bool IsPartialBy(AsnReader list)
    {
        var extensions = list.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        while (extensions.HasData)
        {
            var extension = extensions.ReadSequence();
            var oid = extension.ReadObjectIdentifier();
            var critical = extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && extension.ReadBoolean();
            if (critical || oid == DeltaOid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a tag is a time's.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsTime(Asn1Tag tag) => tag.HasSameClassAndValue(Asn1Tag.UtcTime) || tag.HasSameClassAndValue(Asn1Tag.GeneralizedTime);

    /// <summary>
    /// Reads a time (either form).
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The time.</returns>
    /// <exception cref="AsnContentException">It is none.</exception>
    private static DateTimeOffset ReadTime(AsnReader reader)
        => reader.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();
}
