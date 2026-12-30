using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;

namespace ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;

/// <summary>
/// Body of <c>PUT /api/v1/registration-journals/{id}</c>.
/// </summary>
/// <param name="Name">The name (of a built-in journal it stays).</param>
/// <param name="IsActive">Whether documents are registered in it.</param>
/// <param name="Revision">The revision of the journal the change was made from.</param>
/// <param name="IndexTemplate">The template of the indexes (none: the default one).</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="UnitIds">The units whose documents it takes, with those under them; none for every unit.</param>
public sealed record UpdateRegistrationJournalRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(RegistrationJournal.NameMaxLength)] string Name,
    [Display(Name = "Статус")][Required] bool? IsActive,
    [Display(Name = "Версія запису")][Required] string? Revision,
    [Display(Name = "Шаблон індексу")][MaxLength(NumberTemplates.MaxLength)] string? IndexTemplate = null,
    int SortOrder = 0,
    [Display(Name = "Підрозділи")][MaxLength(RegistrationJournal.MaxUnits)] IReadOnlyList<Guid>? UnitIds = null)
{
    /// <summary>
    /// The settings of the request.
    /// </summary>
    /// <returns>The settings.</returns>
    public RegistrationJournalSettingsDto ToSettings() => new(IndexTemplate, SortOrder, IsActive!.Value, UnitIds ?? []);
}
