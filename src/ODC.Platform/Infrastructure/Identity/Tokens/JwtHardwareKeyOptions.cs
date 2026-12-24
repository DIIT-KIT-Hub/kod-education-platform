namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// A signing key that never leaves its hardware — an HSM, a TPM or a cloud's key service (section
/// <c>Authentication:Jwt:HardwareKey</c>): it takes the place of <see cref="JwtOptions.SigningKeyPath"/>. How the hardware
/// is connected: <c>docs/DEPLOYMENT.md</c>.
/// </summary>
public sealed class JwtHardwareKeyOptions
{
    /// <summary>
    /// Gets or sets what holds the key. On Linux an OpenSSL 3 provider (<c>pkcs11</c>, <c>tpm2</c>), or several separated by
    /// commas, which are loaded together in this order; on Windows a CNG key storage provider (<c>Microsoft Platform Crypto
    /// Provider</c> is the TPM).
    /// </summary>
    public string? Provider { get; set; }

    /// <summary>
    /// Gets or sets the key: on Linux the URI the provider opens (<c>pkcs11:token=odc;object=jwt;type=private</c>,
    /// <c>handle:0x81000001</c>), on Windows the key's name. A PIN never stands here: the URI names its file
    /// (<c>pin-source=file:/run/secrets/…</c>).
    /// </summary>
    public string? Key { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the key belongs to the computer and not to the service's account (Windows
    /// only).
    /// </summary>
    public bool MachineKey { get; set; }
}
