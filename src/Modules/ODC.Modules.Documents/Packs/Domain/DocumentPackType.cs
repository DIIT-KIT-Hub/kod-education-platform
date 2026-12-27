using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// A type of documents of a pack.
/// </summary>
/// <param name="Code">The code of the type, which begins with the pack's identifier.</param>
/// <param name="Name">The name in Ukrainian, as it is stored.</param>
/// <param name="Description">What the type is for, in Ukrainian, as it is stored.</param>
/// <param name="NumberSuffix">What its numbers end with when it counts on its own; <see langword="null"/> for the shared
/// sequence of the organization.</param>
/// <param name="TakesRoute">Whether a new document of it begins with the route of the pack.</param>
/// <param name="Fields">The own fields.</param>
/// <param name="Signs">The signs by which a file is taken for the type; without any its name alone tells it.</param>
public sealed record DocumentPackType(
    string Code,
    string Name,
    string Description,
    string? NumberSuffix,
    bool TakesRoute,
    IReadOnlyList<DocumentFieldDefinition> Fields,
    IReadOnlyList<TypeSign>? Signs = null)
{
    /// <summary>
    /// Gets the template of the registration numbers.
    /// </summary>
    public string NumberTemplate => NumberSuffix is null ? NumberTemplates.Default : $"{NumberTemplates.Default}-{NumberSuffix}";

    /// <summary>
    /// Makes the type by the rules a type written by hand has.
    /// </summary>
    /// <param name="sortOrder">The place in the lists.</param>
    /// <param name="routeId">The base route a new document begins with.</param>
    /// <returns>The type, not saved yet.</returns>
    public DocumentType Create(int sortOrder, Guid? routeId)
    {
        var type = new DocumentType(Code, Name);
        type.Describe(Description, sortOrder, isActive: true);
        type.Number(NumberTemplate, NumberSuffix is not null);
        type.OfferRoute(routeId);
        type.Define(Fields);
        type.RecognizeBy(Signs);
        return type;
    }
}
