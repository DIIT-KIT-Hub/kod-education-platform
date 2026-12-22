using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a signature carries beside its value to be verified later: the unsigned attributes of CAdES, the unsigned
/// properties of XAdES, the document security store of a PDF. The level of a signature follows from it
/// (<see cref="SignatureLevels"/>).
/// </summary>
internal sealed record ValidationData
{
    /// <summary>
    /// The signature time-stamp attribute.
    /// </summary>
    private const string TimeStampOid = "1.2.840.113549.1.9.16.2.14";

    /// <summary>
    /// The complete certificate references attribute (CAdES-C).
    /// </summary>
    private const string CertificateReferencesOid = "1.2.840.113549.1.9.16.2.21";

    /// <summary>
    /// The complete revocation references attribute (CAdES-C).
    /// </summary>
    private const string RevocationReferencesOid = "1.2.840.113549.1.9.16.2.22";

    /// <summary>
    /// The certificate values attribute (CAdES-X Long).
    /// </summary>
    private const string CertificateValuesOid = "1.2.840.113549.1.9.16.2.23";

    /// <summary>
    /// The revocation values attribute (CAdES-X Long).
    /// </summary>
    private const string RevocationValuesOid = "1.2.840.113549.1.9.16.2.24";

    /// <summary>
    /// Gets a value indicating whether it references the certificates and the revocation data (CAdES-C).
    /// </summary>
    public bool HasReferences { get; init; }

    /// <summary>
    /// Gets a value indicating whether it holds the certificates of the chain.
    /// </summary>
    public bool HasCertificates { get; init; }

    /// <summary>
    /// Gets the revocation data it holds: OCSP answers and revocation lists.
    /// </summary>
    public IReadOnlyList<byte[]> Revocation { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether every signature time-stamp holds the validation data of its own authority (CAdES-X Long
    /// with the CA's data).
    /// </summary>
    public bool HasAuthorityData { get; init; }

    /// <summary>
    /// Gets the archive time-stamps of a XAdES signature (their tokens).
    /// </summary>
    public IReadOnlyList<byte[]> ArchiveStamps { get; init; } = [];

    /// <summary>
    /// Reads what a signer of a CMS signature carries.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The data.</returns>
    public static ValidationData Of(SignerInfo signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        var stamps = Values(signer, TimeStampOid);
        return OfSigner(signer) with { HasAuthorityData = stamps.Count > 0 && stamps.TrueForAll(HasAuthority) };
    }

    /// <summary>
    /// Whether the revocation data says a certificate was in force: an OCSP answer names it as good, or a whole
    /// revocation list of its issuer does not hold it, and nothing names it as revoked. What the data is worth — who signed it —
    /// is not decided here: the server asks the authority itself (<see cref="CertificateStatus"/>); this tells whether
    /// the signature carries what its level promises.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    public bool Covers(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var serial = new BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: false, isBigEndian: true);
        var covered = false;
        foreach (var value in Revocation)
        {
            if (OcspAnswer.Read(value) is { } answer)
            {
                var states = answer.Statuses.Where(s => s.Serial == serial).ToList();
                if (states.Exists(static s => s.Revoked))
                {
                    return false;
                }

                covered |= states.Exists(static s => s.Good);
            }
            else if (RevocationList.Read(value) is { } list && list.IsOfIssuerOf(certificate))
            {
                if (list.Revoked.Contains(serial))
                {
                    return false;
                }

                covered |= !list.IsPartial;
            }
        }

        return covered;
    }

    /// <summary>
    /// Reads the attributes of a signer but its time-stamps.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The data.</returns>
    private static ValidationData OfSigner(SignerInfo signer) => new()
    {
        HasReferences = Values(signer, CertificateReferencesOid).Count > 0 && Values(signer, RevocationReferencesOid).Count > 0,
        HasCertificates = Values(signer, CertificateValuesOid).Exists(HoldsCertificate),
        Revocation = [.. Values(signer, RevocationValuesOid).SelectMany(RevocationIn)],
    };

    /// <summary>
    /// Whether a time-stamp token holds the certificates and the revocation data of the authority that made it.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasAuthority(byte[] token)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(token);
            if (cms.SignerInfos.Count != 1)
            {
                return false;
            }

            var signer = cms.SignerInfos[0];
            var data = OfSigner(signer);
            return data.HasCertificates && (signer.Certificate is { } authority ? data.Covers(authority) : data.Revocation.Count > 0);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// The values of an unsigned attribute.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>The encodings.</returns>
    private static List<byte[]> Values(SignerInfo signer, string oid)
        => [.. signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Where(a => a.Oid.Value == oid).SelectMany(static a => a.Values.Cast<AsnEncodedData>()).Select(static v => v.RawData)];

    /// <summary>
    /// Whether the certificate values attribute holds a certificate at all.
    /// </summary>
    /// <param name="value">The attribute's value.</param>
    /// <returns>Whether it does.</returns>
    private static bool HoldsCertificate(byte[] value) => CarriedCertificates.OfValue(value) is { Count: > 0 };

    /// <summary>
    /// The revocation lists and OCSP answers of the revocation values attribute (RFC 5126 §6.3.4: <c>[0]</c> the lists, <c>[1]</c>
    /// the basic OCSP answers).
    /// </summary>
    /// <param name="value">The attribute's value.</param>
    /// <returns>The encodings; none when it cannot be read.</returns>
    private static List<byte[]> RevocationIn(byte[] value)
    {
        var found = new List<byte[]>();
        try
        {
            var values = new AsnReader(value, AsnEncodingRules.BER).ReadSequence();
            while (values.HasData)
            {
                var tag = values.PeekTag();
                if (tag is not { TagClass: TagClass.ContextSpecific, TagValue: 0 or 1 })
                {
                    values.ReadEncodedValue();
                    continue;
                }

                var list = values.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, tag.TagValue)).ReadSequence();
                while (list.HasData)
                {
                    found.Add(list.ReadEncodedValue().ToArray());
                }
            }

            return found;
        }
        catch (AsnContentException)
        {
            return [];
        }
    }
}
