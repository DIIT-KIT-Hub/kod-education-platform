using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Dtos;

/// <summary>
/// A contact as the form of a counterparty sends it.
/// </summary>
/// <param name="FullName">The person's full name.</param>
/// <param name="Position">Their position.</param>
/// <param name="Email">Their e-mail address.</param>
/// <param name="Phone">Their phone.</param>
/// <param name="Note">A note.</param>
public sealed record CounterpartyContactInputDto(
    [Display(Name = "Контактна особа")][Required][MaxLength(CounterpartyContact.FullNameMaxLength)] string FullName,
    [Display(Name = "Посада")][MaxLength(CounterpartyContact.PositionMaxLength)] string? Position,
    [Display(Name = "Електронна пошта")][MaxLength(CounterpartyContact.EmailMaxLength)] string? Email,
    [Display(Name = "Телефон")][MaxLength(CounterpartyContact.PhoneMaxLength)] string? Phone,
    [Display(Name = "Примітка")][MaxLength(CounterpartyContact.NoteMaxLength)] string? Note);
