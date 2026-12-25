namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// What installing a pack would do now.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="FreeTypes">How many more types of documents the organization may have.</param>
/// <param name="Types">The types.</param>
/// <param name="Route">The base route.</param>
public sealed record DocumentPackPreviewDto(string Id, string Name, string Description, int FreeTypes, IReadOnlyList<DocumentPackTypeDto> Types, DocumentPackRouteDto Route);
