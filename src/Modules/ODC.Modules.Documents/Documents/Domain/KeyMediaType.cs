namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Storage type of the private key used for signing.
/// </summary>
public enum KeyMediaType
{
    /// <summary>File key container (Key-6.dat, *.pfx, *.jks, *.zs2).</summary>
    File = 0,

    /// <summary>Remote (cloud) key held by a qualified trust service provider.</summary>
    Cloud = 2,

    /// <summary>
    /// A key the cabinet never saw: the person signed in a program of their own and gave the cabinet the signed file (a signer
    /// with a certificate issued in the EU).
    /// </summary>
    External = 3,
}
