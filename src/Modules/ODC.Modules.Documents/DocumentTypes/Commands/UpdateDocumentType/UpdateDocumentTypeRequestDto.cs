using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Letterheads.Dtos;

namespace ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;

/// <summary>
/// Body of <c>PUT /api/v1/document-types/{id}</c>.
/// </summary>
/// <param name="Code">Ignored: a code never changes.</param>
/// <param name="Name">The name (of a built-in type ignored: its name stays).</param>
/// <param name="Description">What the type is for.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether authors may choose the type.</param>
/// <param name="NumberTemplate">The template of the registration numbers (none: <c>{yyyy}/{n}</c>).</param>
/// <param name="HasOwnNumbers">Whether the type counts on its own, from one every year.</param>
/// <param name="DefaultRouteId">The base route of the organization offered for a new document.</param>
/// <param name="Fields">The own fields in their order.</param>
/// <param name="IsContract">Whether the documents of the type are contracts (a built-in type ignores it).</param>
/// <param name="RequiresSignedResolutions">Whether a resolution on a document of the type is given to its people only once its author signed it.</param>
/// <param name="Revision">The revision of the type the change was made from.</param>
/// <param name="NumberedAt">When its documents get their numbers (none: as they are created).</param>
/// <param name="JournalId">The journal its documents are registered in, if any.</param>
/// <param name="Letterhead">The letterhead of its documents written in the cabinet, if any.</param>
/// <param name="Signs">The signs by which a file is taken for the type (left out: those the cabinet brings).</param>
public sealed record UpdateDocumentTypeRequestDto(
    string? Code,
    string Name,
    string? Description,
    int SortOrder,
    bool? IsActive,
    string? NumberTemplate,
    bool? HasOwnNumbers,
    Guid? DefaultRouteId,
    IReadOnlyList<DocumentFieldDefinitionInputDto>? Fields,
    bool? IsContract,
    bool? RequiresSignedResolutions,
    [Display(Name = "Версія запису")][Required] string? Revision,
    DocumentNumbering? NumberedAt = null,
    Guid? JournalId = null,
    DocumentTypeLetterheadInputDto? Letterhead = null,
    IReadOnlyList<TypeSignInputDto>? Signs = null)
    : DocumentTypeRequestDto(Code, Name, Description, SortOrder, IsActive, NumberTemplate, HasOwnNumbers, DefaultRouteId, Fields, IsContract, RequiresSignedResolutions, NumberedAt, JournalId, Letterhead, Signs);
