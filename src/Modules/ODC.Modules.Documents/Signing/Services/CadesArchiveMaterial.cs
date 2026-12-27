namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The validation data to put into a file before its archive time-stamps: what verifies the signatures and every time-stamp there,
/// the previous archive ones included. What the file already has in the same place is not added twice.
/// </summary>
/// <param name="Certificates">The certificates (DER).</param>
/// <param name="RevocationLists">The revocation lists (DER).</param>
/// <param name="OcspAnswers">The OCSP answers: whole ones, or the basic ones signatures keep.</param>
internal sealed record CadesArchiveMaterial(IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> RevocationLists, IReadOnlyList<byte[]> OcspAnswers)
{
    /// <summary>
    /// Gets no data: the file has all it needs.
    /// </summary>
    public static CadesArchiveMaterial None { get; } = new([], [], []);
}
