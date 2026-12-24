using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// An RSA key in hardware: it signs there, one signature at a time (<see cref="JwtHardwareLane"/>), while everything that
/// needs only the public half is done in memory.
/// </summary>
#pragma warning disable S2257 // No algorithm of its own: the signature is the platform's RSA, made by the key in the hardware.
internal sealed class JwtHardwareRsa : RSA
#pragma warning restore S2257
{
    /// <summary>
    /// The key in the hardware.
    /// </summary>
    private readonly RSA _hardware;

    /// <summary>
    /// The public half.
    /// </summary>
    private readonly RSAParameters _public;

    /// <summary>
    /// Whether the key was disposed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtHardwareRsa"/> class.
    /// </summary>
    /// <param name="hardware">The key in the hardware, disposed with this one.</param>
    /// <param name="publicHalf">The public half.</param>
    public JwtHardwareRsa(RSA hardware, RSAParameters publicHalf)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        _hardware = hardware;
        _public = publicHalf;
        KeySizeValue = hardware.KeySize;
    }

    /// <inheritdoc />
    public override byte[] SignHash(byte[] hash, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding)
    {
        ArgumentNullException.ThrowIfNull(hash);
        ArgumentNullException.ThrowIfNull(padding);
        return JwtHardwareLane.Run(() =>
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _hardware.SignHash(hash, hashAlgorithm, padding);
        });
    }

    /// <inheritdoc />
    public override bool VerifyHash(byte[] hash, byte[] signature, HashAlgorithmName hashAlgorithm, RSASignaturePadding padding)
    {
        ArgumentNullException.ThrowIfNull(hash);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(padding);
        using var key = Create(_public);
        return key.VerifyHash(hash, signature, hashAlgorithm, padding);
    }

    /// <inheritdoc />
    public override RSAParameters ExportParameters(bool includePrivateParameters)
        => includePrivateParameters ? throw new CryptographicException("The private key does not leave its hardware.") : _public;

    /// <inheritdoc />
    public override void ImportParameters(RSAParameters parameters)
        => throw new NotSupportedException("A key in hardware is not replaced by another one.");

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _hardware.Dispose();
        }

        base.Dispose(disposing);
    }
}
