using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Letterheads.Dtos;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/document-types</c> and <c>PUT /api/v1/document-types/{id}</c>.
/// </summary>
/// <param name="Code">The stable code of a new type (a change ignores it: a code never changes).</param>
/// <param name="Name">The name (a change of a built-in type ignores it: its name stays).</param>
/// <param name="Description">What the type is for.</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether authors may choose the type.</param>
/// <param name="NumberTemplate">The template of the registration numbers (none: <c>{yyyy}/{n}</c>).</param>
/// <param name="HasOwnNumbers">Whether the type counts on its own, from one every year.</param>
/// <param name="DefaultRouteId">The base route of the organization offered for a new document.</param>
/// <param name="Fields">The own fields in their order.</param>
/// <param name="IsContract">Whether the documents of the type are contracts (a built-in type ignores it).</param>
/// <param name="RequiresSignedResolutions">Whether a resolution on a document of the type is given to its people only once its author signed it.</param>
/// <param name="NumberedAt">When its documents get their numbers (none: as they are created).</param>
/// <param name="JournalId">The journal its documents are registered in, if any.</param>
/// <param name="Letterhead">The letterhead of its documents written in the cabinet, if any.</param>
/// <param name="Signs">The signs by which a file is taken for the type (left out: those the cabinet brings).</param>
public sealed record DocumentTypeRequestDto(
    [Display(Name = "Код")][MaxLength(DocumentType.CodeMaxLength)] string? Code,
    [Display(Name = "Назва")][Required][MaxLength(DocumentType.NameMaxLength)] string Name,
    [Display(Name = "Опис")][MaxLength(DocumentType.DescriptionMaxLength)] string? Description,
    int SortOrder,
    [Display(Name = "Статус")][Required] bool? IsActive,
    [Display(Name = "Шаблон номера")][MaxLength(NumberTemplates.MaxLength)] string? NumberTemplate,
    [Display(Name = "Власна нумерація")][Required] bool? HasOwnNumbers,
    Guid? DefaultRouteId,
    [Display(Name = "Власні поля")][MaxLength(DocumentFields.MaxFields)] IReadOnlyList<DocumentFieldDefinitionInputDto>? Fields,
    [Display(Name = "Вид є договором")][Required] bool? IsContract,
    [Display(Name = "Підписання доручень")][Required] bool? RequiresSignedResolutions,
    DocumentNumbering? NumberedAt = null,
    Guid? JournalId = null,
    DocumentTypeLetterheadInputDto? Letterhead = null,
    [Display(Name = "Ознаки виду")][MaxLength(TypeSign.MaxPerType)] IReadOnlyList<TypeSignInputDto>? Signs = null)
{
    /// <summary>
    /// What the request sets of a type besides its code and name.
    /// </summary>
    /// <returns>The settings.</returns>
    public DocumentTypeSettings ToSettings()
        => new(
            Description,
            SortOrder,
            IsActive!.Value,
            NumberTemplate,
            HasOwnNumbers!.Value,
            DefaultRouteId,
            DocumentFieldDefinitionInputDto.Read(Fields),
            NumberedAt ?? DocumentNumbering.OnCreation,
            JournalId,
            IsContract!.Value,
            Letterhead?.LetterheadId,
            Letterhead?.ToRequisites(),
            RequiresSignedResolutions!.Value,
            TypeSignInputDto.Read(Signs));
}
