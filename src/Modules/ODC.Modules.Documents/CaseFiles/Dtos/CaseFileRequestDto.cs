using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// The line of the nomenclature a case is made by; the body of <c>POST /api/v1/case-files</c>.
/// </summary>
/// <param name="Year">The year of the nomenclature (only for a new case; a change leaves it as it is).</param>
/// <param name="Index">The index, unique in the year.</param>
/// <param name="Title">The title.</param>
/// <param name="OrganizationUnitId">The unit that keeps the case.</param>
/// <param name="RetentionKind">How the retention period is set.</param>
/// <param name="RetentionYears">The number of years, only for a period in years.</param>
/// <param name="ScheduleReference">The article of the schedule of documents.</param>
/// <param name="Notes">Notes.</param>
public record CaseFileRequestDto(
    [Display(Name = "Рік")][Range(CaseFile.EarliestYear, CaseFile.LatestYear)] int Year,
    [Display(Name = "Індекс справи")][Required][MaxLength(CaseFile.IndexMaxLength)] string Index,
    [Display(Name = "Заголовок справи")][Required][MaxLength(CaseFile.TitleMaxLength)] string Title,
    [Display(Name = "Підрозділ")][Required] Guid? OrganizationUnitId,
    [Display(Name = "Строк зберігання")][Required] CaseRetentionKind? RetentionKind,
    [Display(Name = "Строк зберігання")][Range(1, CaseRetention.MaxYears)] int? RetentionYears,
    [Display(Name = "Стаття за переліком")][MaxLength(CaseFile.ScheduleReferenceMaxLength)] string? ScheduleReference,
    [Display(Name = "Примітки")][MaxLength(CaseFile.NotesMaxLength)] string? Notes)
{
    /// <summary>
    /// Reads the line of the nomenclature.
    /// </summary>
    /// <returns>The line.</returns>
    internal CaseFileDetails ToDetails()
        => new(Index, Title, OrganizationUnitId!.Value, new CaseRetention(RetentionKind!.Value, RetentionYears), ScheduleReference, Notes);
}
