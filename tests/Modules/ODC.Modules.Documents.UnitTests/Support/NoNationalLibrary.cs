using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A server without the IIT library that records what it was asked: it verifies nothing.
/// </summary>
internal sealed class NoNationalLibrary : INationalSignatures
{
    /// <summary>
    /// Gets the names of the methods called, in order.
    /// </summary>
    public List<string> Calls { get; } = [];

    /// <summary>
    /// Gets what the library answers when it is asked for a digest (nothing by default).
    /// </summary>
    public Func<string, byte[], byte[]?> Hash { get; init; } = static (_, _) => null;

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyAsync(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Record(nameof(VerifyAsync));

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyTimeStampAsync(byte[] token, byte[]? data, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Record(nameof(VerifyTimeStampAsync));

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyAsicAsync(NationalContainer container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Record(nameof(VerifyAsicAsync));

    /// <inheritdoc />
    public Task<X509Certificate2?> XmlSignerAsync(byte[] xml, int index, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(XmlSignerAsync));
        return Task.FromResult<X509Certificate2?>(null);
    }

    /// <inheritdoc />
    public Task<NationalSignatureResult> VerifyXmlAsync(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
        => Record(nameof(VerifyXmlAsync));

    /// <inheritdoc />
    public Task<byte[]?> HashAsync(string algorithm, byte[] data, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(HashAsync));
        return Task.FromResult(Hash(algorithm, data));
    }

    /// <inheritdoc />
    public Task<NationalSignatureState> DescribeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>
    /// Records a call.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The library's answer: unavailable.</returns>
    private Task<NationalSignatureResult> Record(string method)
    {
        Calls.Add(method);
        return Task.FromResult(NationalSignatureResult.Unavailable);
    }
}
