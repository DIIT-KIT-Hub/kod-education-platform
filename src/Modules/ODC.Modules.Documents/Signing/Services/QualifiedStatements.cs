using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What the statements of a certificate say of it (the extension <c>qcStatements</c>: RFC 3739, ETSI EN 319 412-5; audit
/// SIG-03). A certificate is qualified when it says so — by the European statement of compliance or by the national one,
/// which the joint order of the Ministry of Justice and the State Special Communications Service of 01.02.2019
/// № 316/5/57 defines and which older Ukrainian certificates carry alone — not because the extension is there. The
/// statement of the type (<c>QcType</c>) is optional and most Ukrainian certificates of persons have none; where it is
/// present it must name electronic signatures.
/// </summary>
internal static class QualifiedStatements
{
    /// <summary>
    /// The extension.
    /// </summary>
    public const string Oid = "1.3.6.1.5.5.7.1.3";

    /// <summary>
    /// The statement that the certificate is an EU qualified one (<c>id-etsi-qcs-QcCompliance</c>).
    /// </summary>
    private const string ComplianceOid = "0.4.0.1862.1.1";

    /// <summary>
    /// The statement that the certificate is a qualified one under the law of Ukraine.
    /// </summary>
    private const string NationalComplianceOid = "1.2.804.2.1.1.1.2.1";

    /// <summary>
    /// The statement of what the certificate is for (<c>id-etsi-qcs-QcType</c>).
    /// </summary>
    private const string TypeOid = "0.4.0.1862.1.6";

    /// <summary>
    /// The type of electronic signatures (<c>id-etsi-qct-esign</c>).
    /// </summary>
    private const string SignatureTypeOid = "0.4.0.1862.1.6.1";

    /// <summary>
    /// The type of electronic seals (<c>id-etsi-qct-eseal</c>).
    /// </summary>
    private const string SealTypeOid = "0.4.0.1862.1.6.2";

    /// <summary>
    /// The extended key usage of an electronic seal in Ukrainian certificates.
    /// </summary>
    private const string SealUsageOid = "1.2.804.2.1.1.1.3.9";

    /// <summary>
    /// The ETSI certificate type "electronic seal" (<c>id-etsi-qct-eseal</c>).
    /// </summary>
    private const string SealTypeOid = "0.4.0.1862.1.6.2";

    /// <summary>
    /// Whether a certificate states that it is a qualified one.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsQualified(X509Certificate2 certificate)
        => Read(certificate) is { } statements && (statements.ContainsKey(ComplianceOid) || statements.ContainsKey(NationalComplianceOid));

    /// <summary>
    /// Whether a certificate states that it is for something else than electronic signatures: a seal or a web site.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsForAnother(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return HasSealUsage(certificate)
            || (Read(certificate) is { } statements && statements.TryGetValue(TypeOid, out var types) && !Names(types, SignatureTypeOid));
    }

    /// <summary>
    /// Whether a certificate is one of an electronic seal: a certificate that is for something else than signatures
    /// (<see cref="IsForAnother"/>, so none is both) and says for what — by the type of its statement, or, without a type,
    /// by the national key usage. A type that names something else (a web site) beside that usage makes it no seal.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsSeal(X509Certificate2 certificate)
    {
        if (!IsForAnother(certificate))
        {
            return false;
        }

        return Read(certificate) is { } statements && statements.TryGetValue(TypeOid, out var types)
            ? Names(types, SealTypeOid)
            : HasSealUsage(certificate);
    }

    /// <summary>
    /// Whether a certificate has the national key usage of electronic seals.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasSealUsage(X509Certificate2 certificate)
        => certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(static u => u.EnhancedKeyUsages.OfType<Oid>().Any(static o => o.Value == SealUsageOid));

    /// <summary>
    /// Reads the statements of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>What each statement says (its information, maybe empty); or <see langword="null"/> when there are none, they cannot
    /// be read or one stands there twice.</returns>
    private static Dictionary<string, ReadOnlyMemory<byte>>? Read(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (certificate.Extensions[Oid] is not { } extension)
        {
            return null;
        }

        try
        {
            var reader = new AsnReader(extension.RawData, AsnEncodingRules.BER);
            var list = reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            var statements = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
            while (list.HasData)
            {
                var statement = list.ReadSequence();
                var name = statement.ReadObjectIdentifier();
                if (!statements.TryAdd(name, statement.HasData ? statement.ReadEncodedValue() : default))
                {
                    return null;
                }
            }

            return statements;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a list of identifiers holds one.
    /// </summary>
    /// <param name="list">The encoded list.</param>
    /// <param name="wanted">The identifier.</param>
    /// <returns>Whether it does.</returns>
    private static bool Names(ReadOnlyMemory<byte> list, string wanted)
    {
        try
        {
            var types = new AsnReader(list, AsnEncodingRules.BER).ReadSequence();
            while (types.HasData)
            {
                if (types.ReadObjectIdentifier() == wanted)
                {
                    return true;
                }
            }
        }
        catch (AsnContentException)
        {
            // Types that cannot be read name nothing.
        }

        return false;
    }
}
