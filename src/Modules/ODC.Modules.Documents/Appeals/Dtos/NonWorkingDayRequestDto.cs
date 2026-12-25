using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Body of the requests that add or change a day nobody works.
/// </summary>
/// <param name="Day">The day.</param>
/// <param name="Name">Why nobody works.</param>
public sealed record NonWorkingDayRequestDto(
    [Display(Name = "День")][Required] DateOnly? Day,
    [Display(Name = "Назва")][Required][MaxLength(NonWorkingDay.NameMaxLength)] string Name);
