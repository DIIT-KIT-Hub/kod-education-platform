using ODC.Modules.Documents.Packs.Domain;

namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// A type of a pack.
/// </summary>
/// <param name="Code">The code it is chosen by.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="NumberTemplate">The template of its numbers.</param>
/// <param name="HasOwnNumbers">Whether it counts on its own.</param>
/// <param name="Fields">The labels of its fields.</param>
/// <param name="State">What installing does with it.</param>
/// <param name="ExistingId">The type of the organization that stands in its place.</param>
public sealed record DocumentPackTypeDto(
    string Code,
    string Name,
    string Description,
    string NumberTemplate,
    bool HasOwnNumbers,
    IReadOnlyList<string> Fields,
    DocumentPackItemState State,
    Guid? ExistingId);
