namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// A ready-made set of document types an organization may add to its own. Installing it only makes ordinary types (and a
/// base route): the organization owns them from then on, and nothing follows a later version by itself.
/// </summary>
/// <param name="Id">The stable identifier, a part of the address.</param>
/// <param name="Version">The version: raised whenever something is added.</param>
/// <param name="Name">The name in Ukrainian.</param>
/// <param name="Description">What it is for, in Ukrainian.</param>
/// <param name="FirstSortOrder">The place of its first type in the lists.</param>
/// <param name="Types">The types.</param>
/// <param name="Route">The base route its orders begin with.</param>
public sealed record DocumentPack(
    string Id,
    int Version,
    string Name,
    string Description,
    int FirstSortOrder,
    IReadOnlyList<DocumentPackType> Types,
    DocumentPackRoute Route);
