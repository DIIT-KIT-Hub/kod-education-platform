using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;

/// <summary>
/// Body of <c>POST /api/v1/documents/seal-uses/exports</c>.
/// </summary>
/// <param name="Format">The format of the file.</param>
/// <param name="From">The first Kyiv day of the uses.</param>
/// <param name="To">The last Kyiv day of the uses (inclusive).</param>
/// <param name="UserId">Only the uses of this person.</param>
public sealed record SealUsesExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? UserId = null);
