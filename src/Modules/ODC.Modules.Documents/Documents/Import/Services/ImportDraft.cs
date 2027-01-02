using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// A signed file that may be imported: inspected, nothing stored yet.
/// </summary>
/// <param name="Upload">The file as it was received.</param>
/// <param name="Sha256">Its SHA-256.</param>
/// <param name="Container">What it holds.</param>
/// <param name="Contents">Its documents with the types the cabinet serves them as.</param>
/// <param name="Source">The bytes that were inspected, with the original sent beside them.</param>
internal sealed record ImportDraft(FileUpload Upload, string Sha256, InspectedContainer Container, IReadOnlyList<ImportContent> Contents, SignedContainer Source)
{
    /// <summary>
    /// Gets how many bytes it takes in the storage: the received file and every document that is another file.
    /// </summary>
    public long Size => Upload.Length + Contents.Where(static c => !c.IsContainer).Sum(static c => (long)c.File.Content.Length);

    /// <summary>
    /// Describes the documents for an answer.
    /// </summary>
    /// <returns>The documents.</returns>
    public IReadOnlyList<ImportedContentDto> Describe() => [.. Contents.Select(static c => new ImportedContentDto(c.File.Name, c.File.Content.Length, c.IsKnown))];
}
