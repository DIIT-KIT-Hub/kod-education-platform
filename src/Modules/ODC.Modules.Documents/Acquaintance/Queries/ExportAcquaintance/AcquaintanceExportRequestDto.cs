using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/exports</c>.
/// </summary>
/// <param name="Format">The format of the file.</param>
/// <param name="UnitId">Only people of this unit.</param>
/// <param name="State">Only people in this state.</param>
public sealed record AcquaintanceExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    [Display(Name = "Підрозділ")] Guid? UnitId = null,
    [Display(Name = "Статус")] AcquaintanceEntryState? State = null);
