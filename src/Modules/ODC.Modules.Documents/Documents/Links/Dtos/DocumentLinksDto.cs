namespace ODC.Modules.Documents.Documents.Links.Dtos;

/// <summary>
/// The links of a document to the documents the current user sees.
/// </summary>
/// <param name="Items">The links, those made from the document first.</param>
/// <param name="CanEdit">Whether the user may add links and remove those made from the document now.</param>
public sealed record DocumentLinksDto(IReadOnlyList<DocumentLinkDto> Items, bool CanEdit);
