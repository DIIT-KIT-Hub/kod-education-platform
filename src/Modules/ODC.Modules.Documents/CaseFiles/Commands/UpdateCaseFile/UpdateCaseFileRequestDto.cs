using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;

/// <summary>
/// Body of <c>PUT /api/v1/case-files/{id}</c>.
/// </summary>
/// <param name="Year">The year of the nomenclature (a change leaves it as it is).</param>
/// <param name="Index">The index, unique in the year.</param>
/// <param name="Title">The title.</param>
/// <param name="OrganizationUnitId">The unit that keeps the case.</param>
/// <param name="RetentionKind">How the retention period is set.</param>
/// <param name="RetentionYears">The number of years, only for a period in years.</param>
/// <param name="ScheduleReference">The article of the schedule of documents.</param>
/// <param name="Notes">Notes.</param>
/// <param name="Revision">The revision of the case the change was made from.</param>
public sealed record UpdateCaseFileRequestDto(
    int Year,
    string Index,
    string Title,
    Guid? OrganizationUnitId,
    CaseRetentionKind? RetentionKind,
    int? RetentionYears,
    string? ScheduleReference,
    string? Notes,
    [Display(Name = "Версія запису")][Required] string? Revision) : CaseFileRequestDto(Year, Index, Title, OrganizationUnitId, RetentionKind, RetentionYears, ScheduleReference, Notes);
