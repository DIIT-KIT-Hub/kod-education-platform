namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An archive time-stamp of a XAdES signature with the bytes it must stamp.
/// </summary>
/// <param name="Token">The RFC 3161 token, not verified yet.</param>
/// <param name="Covered">The bytes the standard names (<see cref="XadesSignature.ArchiveInput"/>).</param>
internal sealed record XadesArchiveInput(byte[] Token, byte[] Covered);
