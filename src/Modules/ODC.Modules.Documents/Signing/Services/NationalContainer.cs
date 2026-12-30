using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An ASiC container whose signatures of the national algorithms are verified, with what the library told of it so far: who
/// signed it is read once however many signatures are verified, and the signatures of one certificate are verified once
/// (<see cref="INationalSignatures.VerifyAsicAsync"/>). It belongs to one inspection and is used by one caller at a time.
/// </summary>
/// <param name="content">The container.</param>
internal sealed class NationalContainer(byte[] content)
{
    /// <summary>
    /// The outcome for each certificate asked about, by the certificate.
    /// </summary>
    private readonly Dictionary<string, NationalSignatureResult> _outcomes = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the container's bytes.
    /// </summary>
    public byte[] Content { get; } = content;

    /// <summary>
    /// Gets or sets who signed, as the library reads it: the certificate (DER) of every signature in its order, with
    /// <see cref="NationalSignatureResult.Verified"/> when all of them were read, else why not. It is
    /// <see langword="null"/> until the library answered.
    /// </summary>
    public (NationalSignatureResult Outcome, IReadOnlyList<byte[]> Certificates)? Signers { get; set; }

    /// <summary>
    /// The outcome found before for the signatures of a certificate.
    /// </summary>
    /// <param name="signer">The certificate.</param>
    /// <returns>The outcome, or <see langword="null"/> when it was not asked about yet.</returns>
    public NationalSignatureResult? OutcomeOf(X509Certificate2 signer)
        => _outcomes.TryGetValue(Convert.ToHexString(signer.RawDataMemory.Span), out var outcome) ? outcome : null;

    /// <summary>
    /// Keeps the outcome of the signatures of a certificate, unless the library did not answer: then the next one asks again.
    /// </summary>
    /// <param name="signer">The certificate.</param>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The same outcome.</returns>
    public NationalSignatureResult Keep(X509Certificate2 signer, NationalSignatureResult outcome)
    {
        if (outcome != NationalSignatureResult.Unavailable)
        {
            _outcomes[Convert.ToHexString(signer.RawDataMemory.Span)] = outcome;
        }

        return outcome;
    }
}
