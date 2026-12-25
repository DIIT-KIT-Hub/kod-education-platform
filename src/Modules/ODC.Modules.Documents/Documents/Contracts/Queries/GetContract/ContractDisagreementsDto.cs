using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// The disagreements on a contract as the user sees them: a protocol hidden from them is neither listed nor counted.
/// </summary>
/// <param name="State">Whether there are any and whether they are settled.</param>
/// <param name="Since">Since when it is so; none while there are none.</param>
/// <param name="Protocols">The protocols of disagreements and of their settlement, the newest first.</param>
/// <param name="Note">The note on them; whoever sees the document only as a participant is told none.</param>
/// <param name="CanNote">Whether the user may change the note.</param>
/// <param name="CanAddProtocol">Whether the user may prepare a protocol to the contract.</param>
public sealed record ContractDisagreementsDto(
    ContractDisagreementState State,
    DateTimeOffset? Since,
    IReadOnlyList<ContractRelatedDto> Protocols,
    string? Note,
    bool CanNote,
    bool CanAddProtocol);
