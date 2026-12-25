using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;

/// <summary>
/// A type of documents as authors choose it and the register filters by it.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">The name (of a built-in type translated).</param>
/// <param name="Description">What it is for (not for guests).</param>
/// <param name="IsActive">Whether a new document may take it.</param>
/// <param name="DefaultRouteId">The base route offered for a new document, if any (not for guests).</param>
/// <param name="Fields">The own fields in their order (none for guests).</param>
/// <param name="NumberedAt">When a document of the type gets its number (not for guests).</param>
/// <param name="IsContract">Whether its documents have a card of a contract (not told to guests).</param>
public sealed record DocumentTypeOptionDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    Guid? DefaultRouteId,
    IReadOnlyList<DocumentFieldDefinitionDto> Fields,
    DocumentNumbering? NumberedAt,
    bool IsContract);
