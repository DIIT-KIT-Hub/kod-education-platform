using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// What a document says at the moment it is sent, as far as the conditions of its stages may ask.
/// </summary>
/// <param name="TypeId">The type.</param>
/// <param name="TypeName">Its name.</param>
/// <param name="Definitions">The own fields of the type.</param>
/// <param name="Fields">The values of the document.</param>
/// <param name="UnitPath">The unit of the document with everything above it.</param>
/// <param name="UnitName">The name of the unit.</param>
/// <param name="Amount">The amount of the contract in hryvnias, or <see langword="null"/> while it is not known: the document is no
/// contract, its card has no amount yet, or the amount is in another currency.</param>
internal sealed record RouteFacts(
    Guid TypeId,
    string TypeName,
    IReadOnlyList<DocumentFieldDefinition> Definitions,
    IReadOnlyList<DocumentFieldValue> Fields,
    IReadOnlyCollection<Guid> UnitPath,
    string UnitName,
    decimal? Amount);
