namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// The file made for a document.
/// </summary>
/// <param name="Content">The bytes, or <see langword="null"/> when the file the document has was made of the same content.</param>
/// <param name="Extension">The extension of the file (<c>.pdf</c> or <c>.docx</c>).</param>
/// <param name="Digest">The digest of the content the file was made of.</param>
internal sealed record ComposedFile(byte[]? Content, string Extension, string Digest);
