using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Validation data of a test authority: the certificate with its root, and an answer nobody can read, another one every time.
/// </summary>
/// <param name="root">The root.</param>
internal sealed class ScriptedEvidence(X509Certificate2 root) : IValidationDataSource
{
    /// <summary>
    /// How many answers were given.
    /// </summary>
    private byte _answers;

    /// <summary>
    /// Gets or sets what is said of every certificate.
    /// </summary>
    public CertificateTrustResult Result { get; set; } = CertificateTrustResult.Trusted;

    /// <summary>
    /// Gets or sets the answers about certificates where a file takes only real ones (CAdES), or <see langword="null"/>.
    /// </summary>
    public Func<X509Certificate2, byte[]>? Answer { get; set; }

    /// <inheritdoc />
    public Task<(CertificateTrustResult Result, CertificateEvidence Evidence)> GatherAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var evidence = new CertificateEvidence();
        if (Result == CertificateTrustResult.Trusted)
        {
            evidence.Add(ChainOf(certificate, extra, at));

            // SEQUENCE { INTEGER n }.
            evidence.OcspAnswers.Add(Answer?.Invoke(certificate) ?? [0x30, 0x03, 0x02, 0x01, ++_answers]);
        }

        return Task.FromResult((Result, evidence));
    }

    /// <inheritdoc />
    public CertificateEvidence ChainOf(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at)
    {
        var evidence = new CertificateEvidence();
        evidence.Add(certificate);
        evidence.Add(root);
        return evidence;
    }
}
