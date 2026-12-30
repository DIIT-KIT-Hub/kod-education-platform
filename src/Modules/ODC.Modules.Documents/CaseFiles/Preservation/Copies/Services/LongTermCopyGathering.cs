using System.Text.Json;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Gathers the validation data a file lacks right before it is stamped, and those of the new stamp right after it (kept beside the
/// copy until the next renewal puts them into the file).
/// </summary>
/// <param name="source">Checks certificates and keeps the answers about them.</param>
internal sealed class LongTermCopyGathering(IValidationDataSource source)
{
    /// <summary>
    /// The largest data kept beside a copy: more would be a list of revoked certificates, which the next renewal asks for anew.
    /// </summary>
    private const int MaxPending = 1024 * 1024;

    /// <summary>
    /// Whether what keeps a file verifiable has already ended: the certificate of its newest archive time-stamp, or, without one,
    /// that of any signature time-stamp (of the signer when there is none). A stamp added after that proves nothing. Where every
    /// signature has its own archive time-stamps, the first one to end decides.
    /// </summary>
    /// <param name="reading">The file.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether it has.</returns>
    public static bool HasLapsed(LongTermCopyReading reading, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (reading.StampCount > 0 && reading.NewestStamps.Count > 0)
        {
            return reading.NewestStamps.Any(s => IsOver(s, now));
        }

        var stamps = reading.Subjects.Where(static s => s.IsStampAuthority).ToList();
        return stamps.Count > 0 ? stamps.Exists(s => IsOver(s, now)) : reading.Subjects.Any(s => IsOver(s, now));
    }

    /// <summary>
    /// Gathers what a file lacks. The authority of its newest time-stamp is always asked anew: the new stamp is to show that it was
    /// still in force.
    /// </summary>
    /// <param name="reading">The file.</param>
    /// <param name="pending">What was kept beside it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The data, or why the file must not be stamped now.</returns>
    public async Task<(CertificateEvidence Evidence, LongTermCopyFailure? Failure)> GatherAsync(LongTermCopyReading reading, byte[]? pending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var evidence = Read(pending);
        var kept = new ValidationData { Revocation = [.. evidence.OcspAnswers, .. evidence.RevocationLists] };
        foreach (var subject in reading.Subjects)
        {
            var isCovered = subject.IsCovered || kept.Covers(subject.Certificate);
            if (SignatureAlgorithms.IsNational(subject.Certificate.PublicKey.Oid.Value))
            {
                // Nobody here can ask about it: the data of the signer must be in the signature. Those of an authority are as the
                // provider gave them.
                if (!isCovered && !subject.IsStampAuthority)
                {
                    return (evidence, LongTermCopyFailure.DataMissing);
                }

                // A time-stamp without the certificate of its service: the copy gets it, or the trust list alone would hold it.
                if (!subject.Extra.Contains(subject.Certificate))
                {
                    evidence.Add(subject.Certificate);
                }

                continue;
            }

            if (isCovered && !reading.NewestStamps.Any(newest => ReferenceEquals(subject, newest)))
            {
                evidence.Add(source.ChainOf(subject.Certificate, subject.Extra, subject.At));
                continue;
            }

            var (result, data) = await source.GatherAsync(subject.Certificate, subject.Extra, subject.At, cancellationToken);
            if (result != CertificateTrustResult.Trusted)
            {
                return (evidence, result switch
                {
                    CertificateTrustResult.Revoked => LongTermCopyFailure.CertificateRevoked,
                    CertificateTrustResult.RevocationUnknown => LongTermCopyFailure.StatusUnknown,
                    _ => LongTermCopyFailure.AuthorityUntrusted,
                });
            }

            evidence.Add(data);
        }

        return (evidence, null);
    }

    /// <summary>
    /// Gathers what verifies new time-stamps, asking about each authority once. Without an answer nothing is kept: the next renewal
    /// asks again.
    /// </summary>
    /// <param name="stamps">The time-stamps of one version.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The data as they are kept, or <see langword="null"/>.</returns>
    public async Task<byte[]?> GatherPendingAsync(IReadOnlyList<TimeStamp> stamps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stamps);
        var evidence = new CertificateEvidence();
        foreach (var stamp in stamps.GroupBy(static s => s.Authority.Thumbprint, StringComparer.Ordinal).Select(static g => g.MaxBy(static s => s.At)!))
        {
            var (result, data) = await source.GatherAsync(stamp.Authority, stamp.Extra, stamp.At, cancellationToken);
            if (result != CertificateTrustResult.Trusted)
            {
                return null;
            }

            evidence.Add(data);
        }

        var kept = JsonSerializer.SerializeToUtf8Bytes(evidence);
        return kept.Length <= MaxPending ? kept : null;
    }

    /// <summary>
    /// Whether a certificate has ended.
    /// </summary>
    /// <param name="subject">The certificate.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Whether it has.</returns>
    private static bool IsOver(LongTermCopySubject subject, DateTimeOffset now) => new DateTimeOffset(subject.Certificate.NotAfter) <= now;

    /// <summary>
    /// Reads the data kept beside a copy.
    /// </summary>
    /// <param name="pending">The data.</param>
    /// <returns>What it holds; nothing when it cannot be read.</returns>
    private static CertificateEvidence Read(byte[]? pending)
    {
        if (pending is null)
        {
            return new CertificateEvidence();
        }

        try
        {
            return JsonSerializer.Deserialize<CertificateEvidence>(pending) ?? new CertificateEvidence();
        }
        catch (JsonException)
        {
            return new CertificateEvidence();
        }
    }
}
