namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file with its validation data added, before its archive time-stamps.
/// </summary>
/// <param name="Original">The file as it was.</param>
/// <param name="Extended">The file with the validation data.</param>
/// <param name="Imprints">The digest the time-stamp of each signature must have.</param>
internal sealed record XadesArchiveDraft(byte[] Original, byte[] Extended, IReadOnlyList<byte[]> Imprints);
