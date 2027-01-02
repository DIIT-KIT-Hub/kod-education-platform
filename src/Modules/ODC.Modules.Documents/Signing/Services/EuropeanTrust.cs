using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The trust of one signed file whose signer's certificate was issued in the EU: what the European validation service (EU DSS
/// with the trusted lists of the EU) concluded about that very file stands in the place of the Ukrainian trust list, which
/// does not know the issuer. Everything else — the bytes signed, the cryptography, the level, the times, whose certificate it
/// is — stays the verifier's own work (ADR 0015).
/// </summary>
/// <remarks>
/// The service is asked once, and only when the verifier first needs a certificate trusted: a file it refuses for another
/// reason costs the service nothing. A signer's certificate is trusted when every signature the tool found with it is
/// <c>TOTAL_PASSED</c> and a <c>QESig</c>; a time-stamping service's when every time-stamp the tool found with it is
/// <c>PASSED</c> and of a <c>QTSA</c>. One use per file: the instance remembers what it was told.
/// </remarks>
/// <param name="validator">The client of the validation service.</param>
/// <param name="signed">The signed file, whole.</param>
/// <param name="timeLimit">How long the service may take.</param>
internal sealed class EuropeanTrust(IEuropeanValidator validator, ReadOnlyMemory<byte> signed, TimeSpan timeLimit) : ICertificateTrust
{
    /// <summary>
    /// The sub-indication of revocation data that could not be had now: the same file may pass later.
    /// </summary>
    private const string TryLater = "TRY_LATER";

    /// <summary>
    /// How the sub-indications of a revoked certificate begin.
    /// </summary>
    private const string RevokedPrefix = "REVOKED";

    /// <summary>
    /// The one question to the service, once it was asked.
    /// </summary>
    private Task<EuropeanValidationAnswer>? _asked;

    /// <summary>
    /// Gets how the service answered when it gave no conclusions, or <see langword="null"/>.
    /// </summary>
    public EuropeanValidationResult? Failure { get; private set; }

    /// <summary>
    /// Gets the conclusion by which the signer's certificate was trusted, or <see langword="null"/>.
    /// </summary>
    public EuropeanFinding? Confirmed { get; private set; }

    /// <summary>
    /// Gets the tool's own words about what it did not confirm (of the signature or of a time-stamp), or <see langword="null"/>.
    /// </summary>
    public string? Denied { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the tool could not tell now what it may tell later.
    /// </summary>
    public bool MayPassLater { get; private set; }

    /// <summary>
    /// Gets the moment of the trusted lists the conclusions rest on, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? ListsAt { get; private set; }

    /// <inheritdoc />
    public async Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate, X509Certificate2Collection extra, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        _asked ??= validator.ValidateAsync(signed, ReadOnlyMemory<byte>.Empty, timeLimit, cancellationToken);
        var answer = await _asked;
        if (answer is not { Result: EuropeanValidationResult.Done, Validation: { } validation })
        {
            Failure = answer.Result == EuropeanValidationResult.Done ? EuropeanValidationResult.Unavailable : answer.Result;
            return CertificateTrustResult.RevocationUnknown;
        }

        ListsAt = validation.ListsAt;
        var digest = Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
        var signatures = validation.Signatures.Where(s => string.Equals(s.CertificateSha256, digest, StringComparison.Ordinal)).ToList();
        return signatures.Count > 0 ? OfSigner(signatures) : OfStamps(validation, digest);
    }

    /// <summary>
    /// Every certificate a file carries may be there: the service builds the chain to the trusted lists itself, and nothing
    /// of such a file is given to the national library.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool MayBeCarried(X509Certificate2 certificate) => true;

    /// <summary>
    /// No certificate is one of the Ukrainian trust list here, so a time-stamping service needs its critical usage.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    public bool IsListed(X509Certificate2 certificate) => false;

    /// <summary>
    /// Nothing: a time-stamp that carries no certificate of its service decides nothing here.
    /// </summary>
    /// <returns>An empty collection.</returns>
    public X509Certificate2Collection AllListed() => [];

    /// <summary>
    /// The tool's words about a signature: its indication, sub-indication and qualification.
    /// </summary>
    /// <param name="finding">The conclusion.</param>
    /// <returns>The words, separated by commas.</returns>
    internal static string WordsOf(EuropeanFinding finding)
        => string.Join(", ", new[] { finding.Indication, finding.SubIndication, finding.Qualification }.Where(static w => !string.IsNullOrEmpty(w)));

    /// <summary>
    /// Judges the signer's certificate by the signatures the tool found with it.
    /// </summary>
    /// <param name="signatures">The conclusions, one at least.</param>
    /// <returns>The outcome.</returns>
    private CertificateTrustResult OfSigner(List<EuropeanFinding> signatures)
    {
        var failed = signatures.Find(static s => !string.Equals(s.Indication, EuropeanFinding.TotalPassed, StringComparison.Ordinal)
            || !string.Equals(s.Qualification, EuropeanFinding.QualifiedSignature, StringComparison.Ordinal));
        if (failed is null)
        {
            Confirmed = signatures[0];
            return CertificateTrustResult.Trusted;
        }

        Denied = WordsOf(failed);
        if (string.Equals(failed.SubIndication, TryLater, StringComparison.Ordinal))
        {
            MayPassLater = true;
            return CertificateTrustResult.RevocationUnknown;
        }

        return failed.SubIndication?.StartsWith(RevokedPrefix, StringComparison.Ordinal) == true ? CertificateTrustResult.Revoked : CertificateTrustResult.Untrusted;
    }

    /// <summary>
    /// Judges the certificate of a time-stamping service by the time-stamps the tool found with it.
    /// </summary>
    /// <param name="validation">The conclusions.</param>
    /// <param name="digest">The SHA-256 of the certificate.</param>
    /// <returns>The outcome: untrusted when the tool knows no time-stamp of that certificate.</returns>
    private CertificateTrustResult OfStamps(EuropeanValidation validation, string digest)
    {
        var stamps = validation.Signatures
            .SelectMany(static s => s.Timestamps ?? [])
            .Where(t => string.Equals(t.CertificateSha256, digest, StringComparison.Ordinal))
            .ToList();
        var failed = stamps.Find(static t => !string.Equals(t.Indication, EuropeanFinding.Passed, StringComparison.Ordinal)
            || !string.Equals(t.Qualification, EuropeanFinding.QualifiedTimeStamp, StringComparison.Ordinal));
        if (stamps.Count > 0 && failed is null)
        {
            return CertificateTrustResult.Trusted;
        }

        // A time-stamp that is not confirmed only lowers the level the verifier finds; it says why when nothing else does.
        Denied ??= failed is null ? null : string.Join(", ", new[] { failed.Indication, failed.Qualification }.Where(static w => !string.IsNullOrEmpty(w)));
        return CertificateTrustResult.Untrusted;
    }
}
