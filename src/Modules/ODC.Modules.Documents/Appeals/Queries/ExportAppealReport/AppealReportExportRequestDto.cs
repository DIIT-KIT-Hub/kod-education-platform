using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;

/// <summary>
/// Body of <c>POST /api/v1/appeals/report-exports</c>.
/// </summary>
/// <param name="Format">The format of the file.</param>
/// <param name="From">The first Kyiv day of the registration.</param>
/// <param name="To">The last one.</param>
public sealed record AppealReportExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    [Display(Name = "Початок періоду")][Required] DateOnly? From,
    [Display(Name = "Кінець періоду")][Required] DateOnly? To);
