using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// What the document of an imported file is registered with.
/// </summary>
/// <param name="AuthorId">Who imports it.</param>
/// <param name="UnitId">The unit.</param>
/// <param name="UnitCode">The code of the unit, for the number.</param>
/// <param name="Type">The type.</param>
/// <param name="Title">The title, or <see langword="null"/> for the name of the file.</param>
/// <param name="DocumentDate">The day the document bears.</param>
/// <param name="Fields">The values of the type's own fields, checked against it.</param>
/// <param name="Tags">The tags.</param>
/// <param name="Counterparties">The counterparties.</param>
internal sealed record ImportDetails(
    Guid AuthorId,
    Guid UnitId,
    string UnitCode,
    DocumentType Type,
    string? Title,
    DateOnly? DocumentDate,
    IReadOnlyList<DocumentFieldValue> Fields,
    IReadOnlyList<string> Tags,
    IReadOnlyList<Guid> Counterparties);
