using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Dtos;

namespace ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;

/// <summary>
/// Body of <c>PUT /api/v1/counterparties/{id}</c>.
/// </summary>
/// <param name="Kind">Who the counterparty is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code: ЄДРПОУ of a legal entity, else the taxpayer number (optional for a person).</param>
/// <param name="Address">The address.</param>
/// <param name="Note">The note.</param>
/// <param name="Contacts">The contacts in their order; they replace the former ones as a whole.</param>
/// <param name="Revision">The revision of the counterparty the change was made from.</param>
public sealed record UpdateCounterpartyRequestDto(
    CounterpartyKind? Kind,
    string Name,
    string? ShortName,
    string? Code,
    string? Address,
    string? Note,
    IReadOnlyList<CounterpartyContactInputDto>? Contacts,
    [Display(Name = "Версія запису")][Required] string? Revision) : CounterpartyRequestDto(Kind, Name, ShortName, Code, Address, Note, Contacts);
