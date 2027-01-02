using System.Text;
using System.Xml.Linq;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Validation data as XAdES keeps it: <c>xades:CertificateValues</c> and <c>xades:RevocationValues</c>.
/// </summary>
/// <param name="Certificates">The certificates (DER).</param>
/// <param name="RevocationLists">The revocation lists (DER).</param>
/// <param name="OcspAnswers">The whole OCSP answers (DER).</param>
internal sealed record XadesValues(IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> RevocationLists, IReadOnlyList<byte[]> OcspAnswers)
{
    /// <summary>
    /// The namespace of the values.
    /// </summary>
    private static readonly XNamespace Xades = XadesArchive.Namespace;

    /// <summary>
    /// Gets no data.
    /// </summary>
    public static XadesValues None { get; } = new([], [], []);

    /// <summary>
    /// Gets a value indicating whether there is no data.
    /// </summary>
    public bool IsEmpty => Certificates.Count == 0 && RevocationLists.Count == 0 && OcspAnswers.Count == 0;

    /// <summary>
    /// Gets a value indicating whether every value is what its element says: a certificate, a revocation list, a whole OCSP answer.
    /// </summary>
    public bool AreSound
        => Certificates.All(CadesArchiveStamp.IsCertificate)
            && RevocationLists.All(CadesArchiveStamp.IsRevocationList)
            && OcspAnswers.All(static a => ReferenceEquals(CadesArchiveStamp.WholeAnswerOf(a), a));

    /// <summary>
    /// Reads the values an element holds.
    /// </summary>
    /// <param name="holder">The element.</param>
    /// <returns>The values, or <see langword="null"/> when one is no base64.</returns>
    public static XadesValues? In(XElement holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        var revocation = holder.Elements(Xades + "RevocationValues").ToList();
        var certificates = holder.Elements(Xades + "CertificateValues").Elements(Xades + "EncapsulatedX509Certificate").Select(Decoded).ToList();
        var lists = revocation.Elements(Xades + "CRLValues").Elements(Xades + "EncapsulatedCRLValue").Select(Decoded).ToList();
        var answers = revocation.Elements(Xades + "OCSPValues").Elements(Xades + "EncapsulatedOCSPValue").Select(Decoded).ToList();
        return certificates.Contains(null) || lists.Contains(null) || answers.Contains(null)
            ? null
            : new XadesValues([.. certificates.OfType<byte[]>()], [.. lists.OfType<byte[]>()], [.. answers.OfType<byte[]>()]);
    }

    /// <summary>
    /// The bytes an element holds as base64.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    public static byte[]? Decoded(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        try
        {
            return Convert.FromBase64String(element.Value);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the values, in the order of the schema.
    /// </summary>
    /// <param name="text">Where to write.</param>
    public void WriteTo(StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Certificates.Count > 0)
        {
            text.Append("<xades:CertificateValues xmlns:xades=\"" + XadesArchive.Namespace + "\">");
            WriteAll(text, "EncapsulatedX509Certificate", Certificates);
            text.Append("</xades:CertificateValues>");
        }

        if (RevocationLists.Count == 0 && OcspAnswers.Count == 0)
        {
            return;
        }

        text.Append("<xades:RevocationValues xmlns:xades=\"" + XadesArchive.Namespace + "\">");
        if (RevocationLists.Count > 0)
        {
            text.Append("<xades:CRLValues>");
            WriteAll(text, "EncapsulatedCRLValue", RevocationLists);
            text.Append("</xades:CRLValues>");
        }

        if (OcspAnswers.Count > 0)
        {
            text.Append("<xades:OCSPValues>");
            WriteAll(text, "EncapsulatedOCSPValue", OcspAnswers);
            text.Append("</xades:OCSPValues>");
        }

        text.Append("</xades:RevocationValues>");
    }

    /// <summary>
    /// Writes values, each in an element of its own.
    /// </summary>
    /// <param name="text">Where to write.</param>
    /// <param name="name">The name of the element.</param>
    /// <param name="values">The values.</param>
    private static void WriteAll(StringBuilder text, string name, IReadOnlyList<byte[]> values)
    {
        foreach (var value in values)
        {
            text.Append("<xades:").Append(name).Append('>').Append(Convert.ToBase64String(value)).Append("</xades:").Append(name).Append('>');
        }
    }
}
