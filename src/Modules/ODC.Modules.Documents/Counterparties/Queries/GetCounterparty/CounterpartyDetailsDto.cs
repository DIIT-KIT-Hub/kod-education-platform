using ODC.Modules.Documents.Counterparties.Domain;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;

/// <summary>
/// A counterparty with its contacts.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Kind">Who it is.</param>
/// <param name="Name">The full name.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="Code">The code; a taxpayer number is whole only for whoever keeps the directory.</param>
/// <param name="Address">The address.</param>
/// <param name="Note">The note.</param>
/// <param name="IsActive">Whether it is offered to authors.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="UpdatedAt">When it was last changed.</param>
/// <param name="Contacts">The contacts in their order.</param>
/// <param name="CanManage">Whether the current user keeps the directory.</param>
/// <param name="CanDelete">Whether they may delete this one: no document names it.</param>
/// <param name="Revision">The revision a change of the counterparty names.</param>
public sealed record CounterpartyDetailsDto(
    Guid Id,
    CounterpartyKind Kind,
    string Name,
    string? ShortName,
    string? Code,
    string? Address,
    string? Note,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CounterpartyContactDto> Contacts,
    bool CanManage,
    bool CanDelete,
    string Revision);
