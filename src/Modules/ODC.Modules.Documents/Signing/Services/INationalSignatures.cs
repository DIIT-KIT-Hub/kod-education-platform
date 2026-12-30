using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies signatures of the national algorithms (ДСТУ 4145 with ГОСТ 34.311 or ДСТУ 7564), which .NET does not
/// implement, on the server: the signature value over the document, the signer's certificate chain to a CA of the
/// trust list and its status at the CA. Only the signature, the document and certificates are needed: no private key
/// or password ever reaches the server.
/// </summary>
internal interface INationalSignatures
{
    /// <summary>
    /// Verifies a detached CMS signature of a document.
    /// </summary>
    /// <param name="signature">The signature (a CMS SignedData without the content, one signer).</param>
    /// <param name="document">The signed document.</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The outcome (<see cref="NationalSignatureResult.Unavailable"/> while the verifier is not installed or stays busy
    /// longer than the priority waits).
    /// </returns>
    Task<NationalSignatureResult> VerifyAsync(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies one XML signature (XAdES) of a file: its value, the digests of everything it references and the
    /// signer's certificate chain, like <see cref="VerifyAsync"/>.
    /// </summary>
    /// <param name="xml">The XML file that holds the signature (a standalone XAdES file or the signatures file of an
    /// ASiC container).</param>
    /// <param name="index">Which signature of the file it is, in document order.</param>
    /// <param name="references">The data its references to outside files stand for, by the reference's URI exactly as
    /// the signature writes it (none for a signature that holds its data).</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <param name="carried">Every other certificate the signature carries (the verifier may follow their addresses).</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, as <see cref="VerifyAsync"/>.</returns>
    Task<NationalSignatureResult> VerifyXmlAsync(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies the signatures of a person in an ASiC container (ASiC-S or ASiC-E, CAdES or XAdES inside) as the
    /// library reads the container: every signature made with the signer's certificate must cover every data file of
    /// the container (for ASiC-E through the manifest and the digests it gives of them) and be valid, and the
    /// certificate's chain is checked like <see cref="VerifyAsync"/>. Each signature is a turn of its own, so whoever waits
    /// for the verifier gets it between two of them.
    /// </summary>
    /// <param name="container">The container: the same one for all its signatures, which remembers what was read of it.</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <param name="carried">Every other certificate the signature carries (the verifier may follow their addresses).</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, as <see cref="VerifyAsync"/> (<see cref="NationalSignatureResult.Invalid"/> when the container
    /// holds no signature of that certificate).</returns>
    Task<NationalSignatureResult> VerifyAsicAsync(NationalContainer container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// The signer's certificate of one XML signature (XAdES) as the library reads it: the signature names its
    /// certificate by a digest of the national algorithms, which .NET cannot compute.
    /// </summary>
    /// <param name="xml">The XML file that holds the signature.</param>
    /// <param name="index">Which signature of the file it is, in document order.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The certificate, or <see langword="null"/> when the library does not work, stays busy or cannot read
    /// the signature.</returns>
    Task<X509Certificate2?> XmlSignerAsync(byte[] xml, int index, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies an RFC 3161 time-stamp token of the national algorithms over data: its imprint is the hash of the
    /// data, and it is signed by a time-stamping authority whose certificate chains to a CA of the trust list.
    /// </summary>
    /// <param name="token">The token (a CMS SignedData of a <c>TSTInfo</c>).</param>
    /// <param name="data">The data it stamps, or <see langword="null"/> when the caller cannot rebuild it (an archive time-stamp):
    /// the token's own signature and its authority are verified then, not what it stamps.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy (the signature it belongs to).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome (<see cref="NationalSignatureResult.Unavailable"/> while the verifier is not installed or stays busy longer than
    /// the priority waits).</returns>
    Task<NationalSignatureResult> VerifyTimeStampAsync(byte[] token, byte[]? data, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// Computes a digest of the national algorithms (ГОСТ 34.311, ДСТУ 7564), offline.
    /// </summary>
    /// <param name="algorithm">The digest's identifier.</param>
    /// <param name="data">The data.</param>
    /// <param name="priority">Whose turn comes first while the verifier is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digest, or <see langword="null"/> when the library does not work, stays busy or does not know the algorithm.</returns>
    Task<byte[]?> HashAsync(string algorithm, byte[] data, NationalSignaturePriority priority, CancellationToken cancellationToken);

    /// <summary>
    /// Tells whether the verifier works (the readiness check: the signatures of the national algorithms are refused
    /// while it does not).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    Task<NationalSignatureState> DescribeAsync(CancellationToken cancellationToken);
}
