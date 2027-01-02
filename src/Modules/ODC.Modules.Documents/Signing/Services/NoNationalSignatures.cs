using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The national algorithms where they have no place: a file signed with a certificate issued in the EU is never given to the
/// provider's library, whose trust is the Ukrainian list. Whatever would need it is answered as not verifiable.
/// </summary>
internal sealed class NoNationalSignatures : INationalSignatures
{
    /// <summary>
    /// Gets the one instance: it keeps nothing.
    /// </summary>
    public static NoNationalSignatures Instance { get; } = new();

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyAsync(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult(NationalSignatureResult.Unavailable);

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyXmlAsync(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult(NationalSignatureResult.Unavailable);

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyAsicAsync(NationalContainer container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult(NationalSignatureResult.Unavailable);

    /// <inheritdoc />
    public Task<X509Certificate2?> XmlSignerAsync(byte[] xml, int index, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult<X509Certificate2?>(null);

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyTimeStampAsync(byte[] token, byte[]? data, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult(NationalSignatureResult.Unavailable);

    /// <inheritdoc />
    public Task<byte[]?> HashAsync(string algorithm, byte[] data, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Task.FromResult<byte[]?>(null);

    /// <inheritdoc />
    public Task<NationalSignatureState> DescribeAsync(CancellationToken cancellationToken)
        => Task.FromResult(new NationalSignatureState(false, "not used for certificates issued in the EU"));
}
