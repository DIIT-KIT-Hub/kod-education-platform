using ODC.Modules.Documents.Packs.Domain;

namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// The base route of a pack.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Positions">The positions of its steps in their order.</param>
/// <param name="State">What installing does with it.</param>
public sealed record DocumentPackRouteDto(string Name, IReadOnlyList<string> Positions, DocumentPackItemState State);
