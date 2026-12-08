namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Whether the signing library the server gives to browsers (IIT EUSignCP-JS and the bundled trust list in
/// <c>wwwroot/lib/eusign</c>) is the release this version was checked with (review R3-N06/I12; the readiness check). The
/// browser refuses a script that differs by itself; this tells the operator. The Documents module answers it.
/// </summary>
public interface ISigningLibraryIntegrity
{
    /// <summary>
    /// Compares the files with the checked release (hashed again only when a file's size or time changed).
    /// </summary>
    /// <returns>The state.</returns>
    SigningLibraryState Check();
}
