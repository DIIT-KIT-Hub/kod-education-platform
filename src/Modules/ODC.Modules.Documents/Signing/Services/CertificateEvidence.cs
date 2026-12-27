using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The validation data of certificates: what a reader needs to check them years later without asking anybody. Everything here
/// was verified by the server when it was gathered (<see cref="IValidationDataSource"/>).
/// </summary>
internal sealed class CertificateEvidence
{
    /// <summary>
    /// Gets the certificates of the chains and of the responders (DER).
    /// </summary>
    public List<byte[]> Certificates { get; init; } = [];

    /// <summary>
    /// Gets the OCSP answers, whole (<c>OCSPResponse</c>, DER).
    /// </summary>
    public List<byte[]> OcspAnswers { get; init; } = [];

    /// <summary>
    /// Gets the revocation lists (DER).
    /// </summary>
    public List<byte[]> RevocationLists { get; init; } = [];

    /// <summary>
    /// Adds a certificate once.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    public void Add(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        AddOnce(Certificates, certificate.RawData);
    }

    /// <summary>
    /// Adds everything of another one, each value once.
    /// </summary>
    /// <param name="other">The other data.</param>
    public void Add(CertificateEvidence other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Certificates.ForEach(value => AddOnce(Certificates, value));
        other.OcspAnswers.ForEach(value => AddOnce(OcspAnswers, value));
        other.RevocationLists.ForEach(value => AddOnce(RevocationLists, value));
    }

    /// <summary>
    /// Adds a value unless the list has it.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="value">The value.</param>
    private static void AddOnce(List<byte[]> list, byte[] value)
    {
        if (!list.Exists(known => known.AsSpan().SequenceEqual(value)))
        {
            list.Add(value);
        }
    }
}
