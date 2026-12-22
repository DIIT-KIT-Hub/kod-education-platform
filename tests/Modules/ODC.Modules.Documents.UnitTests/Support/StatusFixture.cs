using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The answers of an authority about the state of its certificates: OCSP answers and revocation lists, signed with its
/// key (ECDSA with SHA-256).
/// </summary>
internal static class StatusFixture
{
    /// <summary>
    /// ECDSA with SHA-256.
    /// </summary>
    private const string EcdsaSha256 = "1.2.840.10045.4.3.2";

    /// <summary>
    /// The basic OCSP answer about one certificate, as a signature keeps it.
    /// </summary>
    /// <param name="signer">Who signs the answer.</param>
    /// <param name="issuer">The certificate's issuer, as the answer names it.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="at">The moment the state is of.</param>
    /// <param name="revoked">Whether the certificate is revoked.</param>
    /// <param name="nonce">The nonce the answer repeats, or <see langword="null"/>.</param>
    /// <returns>The answer (DER).</returns>
    public static byte[] Basic(TestAuthority signer, X509Certificate2 issuer, X509Certificate2 certificate, DateTimeOffset at, bool revoked = false, byte[]? nonce = null)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
            {
                writer.WriteEncodedValue(issuer.SubjectName.RawData);
            }

            writer.WriteGeneralizedTime(at, omitFractionalSeconds: true);
            using (writer.PushSequence())
            using (writer.PushSequence())
            {
                var (name, key) = CertificateStatus.Identify(issuer);
                using (writer.PushSequence())
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("1.3.14.3.2.26");
                        writer.WriteNull();
                    }

                    writer.WriteOctetString(name);
                    writer.WriteOctetString(key);
                    writer.WriteInteger(certificate.SerialNumberBytes.Span);
                }

                if (revoked)
                {
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
                    {
                        writer.WriteGeneralizedTime(at.AddHours(-1), omitFractionalSeconds: true);
                    }
                }
                else
                {
                    writer.WriteNull(new Asn1Tag(TagClass.ContextSpecific, 0));
                }

                writer.WriteGeneralizedTime(at, omitFractionalSeconds: true);
            }

            if (nonce is not null)
            {
                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
                using (writer.PushSequence())
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(OcspAnswer.NonceOid);
                    using (writer.PushOctetString())
                    {
                        writer.WriteOctetString(nonce);
                    }
                }
            }
        }

        return Signed(signer, writer.Encode());
    }

    /// <summary>
    /// The answer of an OCSP server: a successful one that holds a basic answer.
    /// </summary>
    /// <param name="basic">The basic answer.</param>
    /// <returns>The answer (DER).</returns>
    public static byte[] Response(byte[] basic)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteEncodedValue([0x0A, 0x01, 0x00]);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(OcspAnswer.BasicOid);
                writer.WriteOctetString(basic);
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// A revocation list.
    /// </summary>
    /// <param name="signer">Who signs the list.</param>
    /// <param name="at">When it was made.</param>
    /// <param name="next">When the next one comes.</param>
    /// <param name="revoked">The revoked certificates.</param>
    /// <returns>The list (DER).</returns>
    public static byte[] List(TestAuthority signer, DateTimeOffset at, DateTimeOffset next, params X509Certificate2[] revoked)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(BigInteger.One);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(EcdsaSha256);
            }

            writer.WriteEncodedValue(signer.Root.SubjectName.RawData);
            writer.WriteUtcTime(at);
            writer.WriteUtcTime(next);
            if (revoked.Length > 0)
            {
                using (writer.PushSequence())
                {
                    foreach (var certificate in revoked)
                    {
                        using (writer.PushSequence())
                        {
                            writer.WriteInteger(certificate.SerialNumberBytes.Span);
                            writer.WriteUtcTime(at);
                        }
                    }
                }
            }
        }

        return Signed(signer, writer.Encode());
    }

    /// <summary>
    /// The nonce an OCSP request asks to repeat.
    /// </summary>
    /// <param name="request">The request (DER).</param>
    /// <returns>The nonce.</returns>
    public static byte[] NonceOf(byte[] request)
    {
        var tbs = new AsnReader(request, AsnEncodingRules.DER).ReadSequence().ReadSequence();
        tbs.ReadSequence();
        var extension = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 2)).ReadSequence().ReadSequence();
        Assert.Equal(OcspAnswer.NonceOid, extension.ReadObjectIdentifier());
        return new AsnReader(extension.ReadOctetString(), AsnEncodingRules.DER).ReadOctetString();
    }

    /// <summary>
    /// Signs what an authority says.
    /// </summary>
    /// <param name="signer">The authority.</param>
    /// <param name="content">What it says (DER).</param>
    /// <returns>The signed structure.</returns>
    private static byte[] Signed(TestAuthority signer, byte[] content)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteEncodedValue(content);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(EcdsaSha256);
            }

            writer.WriteBitString(signer.Sign(content));
        }

        return writer.Encode();
    }
}
