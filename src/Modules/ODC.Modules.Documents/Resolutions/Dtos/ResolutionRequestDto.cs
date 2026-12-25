using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Services;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// Body of a new resolution, on a document or under another resolution.
/// </summary>
/// <param name="Text">What is asked.</param>
/// <param name="DueOn">The last day, in Kyiv time; one under another resolution without a day takes that one's.</param>
/// <param name="IsControlled">Whether its execution is watched.</param>
/// <param name="Assignees">The people: exactly one responsible.</param>
/// <param name="WorkingDays">The last day as a number of working days from today, instead of <paramref name="DueOn"/>.</param>
public sealed record ResolutionRequestDto(
    [Display(Name = "Текст доручення")][Required][MaxLength(Resolution.TextMaxLength)] string Text,
    [Display(Name = "Строк виконання")] DateOnly? DueOn,
    [Display(Name = "Контроль виконання")][Required] bool? IsControlled,
    [Display(Name = "Виконавці")][Required][MaxLength(Resolution.MaxAssignees)] IReadOnlyList<ResolutionPersonDto> Assignees,
    [Display(Name = "Кількість робочих днів")][Range(1, Resolution.MaxWorkingDays)] int? WorkingDays = null)
{
    /// <summary>
    /// The resolution as the rules take it.
    /// </summary>
    /// <returns>The draft.</returns>
    public ResolutionDraft ToDraft() => new(Text, DueOn, IsControlled == true, [.. Assignees.Select(static a => new ResolutionPerson(a.UserId!.Value, a.Part!.Value))], WorkingDays);
}
