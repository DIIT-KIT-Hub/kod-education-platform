namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// A document found in a file signed elsewhere.
/// </summary>
/// <param name="FileName">The name.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="IsViewable">Whether the cabinet knows the type; a file of any other is only downloaded.</param>
public sealed record ImportedContentDto(string FileName, long Size, bool IsViewable);
