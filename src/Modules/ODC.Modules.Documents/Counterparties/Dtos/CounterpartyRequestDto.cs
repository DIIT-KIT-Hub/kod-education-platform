using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/counterparties</c> and <c>PUT /api/v1/counterparties/{id}</c>.
/// </summary>
/// <param name="Kind">Who the counterparty is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code: ЄДРПОУ of a legal entity, else the taxpayer number (optional for a person).</param>
/// <param name="Address">The address.</param>
/// <param name="Note">The note.</param>
/// <param name="Contacts">The contacts in their order; they replace the former ones as a whole.</param>
public sealed record CounterpartyRequestDto(
    [Display(Name = "Вид контрагента")][Required] CounterpartyKind? Kind,
    [Display(Name = "Назва контрагента")][Required][MaxLength(Counterparty.NameMaxLength)] string Name,
    [Display(Name = "Коротка назва")][MaxLength(Counterparty.ShortNameMaxLength)] string? ShortName,
    [Display(Name = "Код")][MaxLength(Counterparty.CodeMaxLength)] string? Code,
    [Display(Name = "Адреса")][MaxLength(Counterparty.AddressMaxLength)] string? Address,
    [Display(Name = "Примітка")][MaxLength(Counterparty.NoteMaxLength)] string? Note,
    [Display(Name = "Контактні особи")][MaxLength(Counterparty.MaxContacts)] IReadOnlyList<CounterpartyContactInputDto>? Contacts)
{
    /// <summary>
    /// The request as the domain takes it.
    /// </summary>
    /// <returns>The data.</returns>
    public CounterpartyData ToData() => new(
        Kind!.Value,
        Name,
        ShortName,
        Code,
        Address,
        Note,
        [.. (Contacts ?? []).Select(static c => new CounterpartyContactData(c.FullName, c.Position, c.Email, c.Phone, c.Note))]);
}
