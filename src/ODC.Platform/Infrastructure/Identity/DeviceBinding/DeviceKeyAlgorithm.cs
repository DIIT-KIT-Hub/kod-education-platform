namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// The algorithms a browser may sign the proofs of its device key with: those the cabinet offers when a sign-in begins.
/// </summary>
public enum DeviceKeyAlgorithm
{
    /// <summary>ECDSA on P-256 with SHA-256.</summary>
    Es256,

    /// <summary>RSASSA-PKCS1-v1_5 with SHA-256 (an older TPM keeps no elliptic curve key).</summary>
    Rs256,
}
