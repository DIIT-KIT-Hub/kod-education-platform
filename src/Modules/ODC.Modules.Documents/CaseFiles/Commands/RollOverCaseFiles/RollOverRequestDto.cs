using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;

/// <summary>
/// Body of <c>POST /api/v1/case-files/roll-over</c>.
/// </summary>
/// <param name="FromYear">The year to copy.</param>
public sealed record RollOverRequestDto(
    [Display(Name = "Рік")][Range(CaseFile.EarliestYear, CaseFile.LatestYear - 1)] int FromYear);
