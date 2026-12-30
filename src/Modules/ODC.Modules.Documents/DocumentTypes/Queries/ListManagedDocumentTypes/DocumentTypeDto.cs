using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Letterheads.Dtos;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;

/// <summary>
/// A type of documents as its administrators see it.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Code">The stable code.</param>
/// <param name="Name">The name (of a built-in type translated, never saved back).</param>
/// <param name="Description">What it is for.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether authors may choose it.</param>
/// <param name="IsBuiltIn">Whether its code and name stay and it is never deleted.</param>
/// <param name="NumberTemplate">The template of the registration numbers.</param>
/// <param name="HasOwnNumbers">Whether it counts on its own, from one every year.</param>
/// <param name="DefaultRouteId">The base route offered for a new document, if any.</param>
/// <param name="Fields">The own fields in their order.</param>
/// <param name="DocumentsCount">How many documents have it.</param>
/// <param name="CanDelete">Whether no document and no template keeps it from being deleted (the base routes that name it are told by the
/// refusal itself).</param>
/// <param name="NumberedAt">When its documents get their numbers.</param>
/// <param name="JournalId">The journal its documents are registered in, if any.</param>
/// <param name="IsContract">Whether its documents are contracts.</param>
/// <param name="Letterhead">The letterhead of its documents written in the cabinet, if any.</param>
/// <param name="RequiresSignedResolutions">Whether the resolutions on its documents must be signed.</param>
/// <param name="Signs">The organization's own signs by which a file is taken for the type; <see langword="null"/> while those the
/// cabinet brings are used.</param>
/// <param name="DefaultSigns">The signs the cabinet brings (none for an own type).</param>
/// <param name="Revision">The revision a change of the type names.</param>
public sealed record DocumentTypeDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    int SortOrder,
    bool IsActive,
    bool IsBuiltIn,
    string NumberTemplate,
    bool HasOwnNumbers,
    Guid? DefaultRouteId,
    IReadOnlyList<DocumentFieldDefinitionDto> Fields,
    int DocumentsCount,
    bool CanDelete,
    DocumentNumbering NumberedAt,
    Guid? JournalId,
    bool IsContract,
    DocumentTypeLetterheadDto? Letterhead,
    bool RequiresSignedResolutions,
    IReadOnlyList<TypeSignDto>? Signs,
    IReadOnlyList<TypeSignDto> DefaultSigns,
    string Revision);
