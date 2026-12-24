namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file an ASiC manifest names.
/// </summary>
/// <param name="Uri">The file.</param>
/// <param name="Algorithm">The digest algorithm.</param>
/// <param name="Digest">The digest.</param>
internal sealed record AsicReference(string Uri, string Algorithm, byte[] Digest);
