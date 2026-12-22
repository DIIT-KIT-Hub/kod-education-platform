using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An OCSP answer (RFC 6960): what a certification authority said of certificates and when. Read from the network
/// (<see cref="CertificateStatus"/>) and from the validation data of a signature (<see cref="SignatureLevels"/>).
/// </summary>
/// <param name="Encoding">The signed answer.</param>
/// <param name="Statuses">What it says of each certificate.</param>
/// <param name="Nonce">The nonce it repeats, if any.</param>
internal sealed record OcspAnswer(SignedEncoding Encoding, IReadOnlyList<OcspAnswer.CertificateState> Statuses, byte[]? Nonce)
{
    /// <summary>
    /// The identifier of the nonce extension.
    /// </summary>
    public const string NonceOid = "1.3.6.1.5.5.7.48.1.2";

    /// <summary>
    /// The identifier of a basic OCSP answer.
    /// </summary>
    public const string BasicOid = "1.3.6.1.5.5.7.48.1.1";

    /// <summary>
    /// The most certificates one answer may speak of.
    /// </summary>
    private const int MaxStatuses = 1000;

    /// <summary>
    /// Reads an answer: a whole one (<c>OCSPResponse</c>, successful) or the basic one inside it, as signatures keep it.
    /// </summary>
    /// <param name="encoded">The answer.</param>
    /// <returns>The answer, or <see langword="null"/> when it is none or names an error.</returns>
    public static OcspAnswer? Read(ReadOnlyMemory<byte> encoded)
    {
        try
        {
            var outer = new AsnReader(encoded, AsnEncodingRules.BER).ReadSequence();
            if (outer.PeekTag().HasSameClassAndValue(Asn1Tag.Enumerated))
            {
                if (outer.ReadEnumeratedBytes().Span is not [0] || !outer.HasData)
                {
                    return null;
                }

                var bytes = outer.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
                return bytes.ReadObjectIdentifier() == BasicOid ? Read(bytes.ReadOctetString()) : null;
            }

            return SignedEncoding.Read(encoded) is { } signed ? ReadBasic(signed) : null;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The certificates the answer carries (its responder's).
    /// </summary>
    /// <returns>The certificates; none when there are none or they cannot be read.</returns>
    public X509Certificate2Collection Certificates()
    {
        var result = new X509Certificate2Collection();
        if (Encoding.Rest.IsEmpty)
        {
            return result;
        }

        try
        {
            var list = new AsnReader(Encoding.Rest, AsnEncodingRules.BER).ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
            while (list.HasData && result.Count < MaxStatuses)
            {
                result.Add(X509CertificateLoader.LoadCertificate(list.ReadEncodedValue().Span));
            }
        }
        catch (Exception exception) when (exception is AsnContentException or System.Security.Cryptography.CryptographicException)
        {
            // What was read so far is all there is: an answer without its responder's certificate is not trusted.
        }

        return result;
    }

    /// <summary>
    /// Reads what a basic answer says.
    /// </summary>
    /// <param name="signed">The signed answer.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="AsnContentException">It is no answer.</exception>
    private static OcspAnswer? ReadBasic(SignedEncoding signed)
    {
        var data = new AsnReader(signed.Signed, AsnEncodingRules.BER).ReadSequence();
        if (data.PeekTag() is { TagClass: TagClass.ContextSpecific, TagValue: 0 })
        {
            data.ReadEncodedValue();
        }

        // The responder's name or key, and when the answer was made.
        data.ReadEncodedValue();
        data.ReadGeneralizedTime();
        var responses = data.ReadSequence();
        var statuses = new List<CertificateState>();
        while (responses.HasData)
        {
            if (statuses.Count == MaxStatuses)
            {
                return null;
            }

            statuses.Add(ReadState(responses.ReadSequence()));
        }

        return new OcspAnswer(signed, statuses, data.HasData ? NonceIn(data.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 1)).ReadSequence()) : null);
    }

    /// <summary>
    /// Reads what an answer says of one certificate.
    /// </summary>
    /// <param name="response">The reader of the single response.</param>
    /// <returns>The state.</returns>
    /// <exception cref="AsnContentException">It is none.</exception>
    private static CertificateState ReadState(AsnReader response)
    {
        var id = response.ReadSequence();
        id.ReadSequence();
        var name = id.ReadOctetString();
        var key = id.ReadOctetString();
        var serial = id.ReadInteger();
        var status = response.PeekTag();
        response.ReadEncodedValue();
        var thisUpdate = response.ReadGeneralizedTime();
        DateTimeOffset? nextUpdate = response.HasData && response.PeekTag() is { TagClass: TagClass.ContextSpecific, TagValue: 0 }
            ? response.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadGeneralizedTime()
            : null;
        var good = status is { TagClass: TagClass.ContextSpecific, TagValue: 0 };
        var revoked = status is { TagClass: TagClass.ContextSpecific, TagValue: 1 };
        return new CertificateState(name, key, serial, good, revoked, thisUpdate, nextUpdate);
    }

    /// <summary>
    /// The nonce among the extensions of an answer.
    /// </summary>
    /// <param name="extensions">The reader of the extensions.</param>
    /// <returns>The nonce, or <see langword="null"/>.</returns>
    /// <exception cref="AsnContentException">They are no extensions.</exception>
    private static byte[]? NonceIn(AsnReader extensions)
    {
        while (extensions.HasData)
        {
            var extension = extensions.ReadSequence();
            var oid = extension.ReadObjectIdentifier();
            if (extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean))
            {
                extension.ReadBoolean();
            }

            var value = extension.ReadOctetString();
            if (oid == NonceOid)
            {
                // The nonce is an octet string within the extension's; older responders repeat the bare bytes.
                if (AsnDecoder.TryReadEncodedValue(value, AsnEncodingRules.BER, out var tag, out var offset, out var length, out var consumed) && tag == Asn1Tag.PrimitiveOctetString && consumed == value.Length)
                {
                    return value.AsSpan(offset, length).ToArray();
                }

                return value;
            }
        }

        return null;
    }

    /// <summary>
    /// What an answer says of one certificate.
    /// </summary>
    /// <param name="IssuerName">The hash of its issuer's name.</param>
    /// <param name="IssuerKey">The hash of its issuer's key.</param>
    /// <param name="Serial">Its serial number.</param>
    /// <param name="Good">Whether it is in force.</param>
    /// <param name="Revoked">Whether it was revoked (neither: the authority does not know it).</param>
    /// <param name="ThisUpdate">The moment the state was known to be right.</param>
    /// <param name="NextUpdate">When newer information is due, if the answer says so.</param>
    internal sealed record CertificateState(byte[] IssuerName, byte[] IssuerKey, BigInteger Serial, bool Good, bool Revoked, DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate);
}
