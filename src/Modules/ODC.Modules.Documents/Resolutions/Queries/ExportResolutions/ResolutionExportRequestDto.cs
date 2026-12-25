using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Resolutions.Dtos;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// Body of <c>POST /api/v1/resolutions/exports</c>: the file format with the filters of the list.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="Scope">Whose resolutions.</param>
/// <param name="State">The state filter.</param>
/// <param name="Search">A part of the text, or of the document's number or title.</param>
public sealed record ResolutionExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    [Display(Name = "Список доручень")][Required] ResolutionListScope? Scope,
    ResolutionListState? State = null,
    [Display(Name = "Пошук")][MaxLength(256)] string? Search = null);
