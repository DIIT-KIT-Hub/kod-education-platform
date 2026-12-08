using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Verifies signatures of the national algorithms (ДСТУ 4145 with ГОСТ 34.311 or ДСТУ 7564), which .NET does not
/// implement, on the server: the signature value over the document, the signer's certificate chain to a CA of the
/// trust list and its status at the CA. Only the signature, the document and certificates are needed: no private key
/// or password ever reaches the server.
/// </summary>
public interface INationalSignatures
{
    /// <summary>
    /// Verifies a detached CMS signature of a document.
    /// </summary>
    /// <param name="signature">The signature (a CMS SignedData without the content, one signer).</param>
    /// <param name="document">The signed document.</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <returns>
    /// The outcome (<see cref="NationalSignatureResult.Unavailable"/> while the verifier is not installed or stays busy
    /// longer than the priority waits).
    /// </returns>
    NationalSignatureResult Verify(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority);

    /// <summary>
    /// Verifies one XML signature (XAdES) of a file: its value, the digests of everything it references and the
    /// signer's certificate chain, like <see cref="Verify"/>.
    /// </summary>
    /// <param name="xml">The XML file that holds the signature (a standalone XAdES file or the signatures file of an
    /// ASiC container).</param>
    /// <param name="index">Which signature of the file it is, in document order.</param>
    /// <param name="references">The data its references to outside files stand for, by the reference's URI exactly as
    /// the signature writes it (none for a signature that holds its data).</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <param name="carried">Every other certificate the signature carries (the verifier may follow their addresses).</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <returns>The outcome, as <see cref="Verify"/>.</returns>
    NationalSignatureResult VerifyXml(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority);

    /// <summary>
    /// Verifies an RFC 3161 time-stamp token of the national algorithms over data: its imprint is the hash of the
    /// data, and it is signed by a time-stamping authority whose certificate chains to a CA of the trust list.
    /// </summary>
    /// <param name="token">The token (a CMS SignedData of a <c>TSTInfo</c>).</param>
    /// <param name="data">The data it stamps.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy (the signature it belongs to).</param>
    /// <returns>The outcome (<see cref="NationalSignatureResult.Unavailable"/> while the verifier is not installed or stays busy longer than
    /// the priority waits).</returns>
    NationalSignatureResult VerifyTimeStamp(byte[] token, byte[] data, NationalSignaturePriority priority);

    /// <summary>
    /// Tells whether the verifier works (the readiness check: the signatures of the national algorithms are refused
    /// while it does not).
    /// </summary>
    /// <returns>The state.</returns>
    NationalSignatureState Describe();
}
