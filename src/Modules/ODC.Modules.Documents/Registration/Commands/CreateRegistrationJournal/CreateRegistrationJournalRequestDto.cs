using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;

namespace ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;

/// <summary>
/// Body of <c>POST /api/v1/registration-journals</c>.
/// </summary>
/// <param name="Code">The stable code, unique in the organization; an index may carry it.</param>
/// <param name="Name">The name.</param>
/// <param name="Flow">The flow of the documents it takes; it never changes.</param>
/// <param name="IndexTemplate">The template of the indexes (none: the default one).</param>
/// <param name="SortOrder">The place in lists.</param>
/// <param name="IsActive">Whether documents are registered in it.</param>
/// <param name="UnitIds">The units whose documents it takes, with those under them; none for every unit.</param>
public sealed record CreateRegistrationJournalRequestDto(
    [Display(Name = "Код")][Required][MaxLength(RegistrationJournal.CodeMaxLength)] string Code,
    [Display(Name = "Назва")][Required][MaxLength(RegistrationJournal.NameMaxLength)] string Name,
    [Display(Name = "Напрям документів")][Required] DocumentFlow? Flow,
    [Display(Name = "Шаблон індексу")][MaxLength(NumberTemplates.MaxLength)] string? IndexTemplate = null,
    int SortOrder = 0,
    bool IsActive = true,
    [Display(Name = "Підрозділи")][MaxLength(RegistrationJournal.MaxUnits)] IReadOnlyList<Guid>? UnitIds = null)
{
    /// <summary>
    /// The settings of the request.
    /// </summary>
    /// <returns>The settings.</returns>
    public RegistrationJournalSettingsDto ToSettings() => new(IndexTemplate, SortOrder, IsActive, UnitIds ?? []);
}
