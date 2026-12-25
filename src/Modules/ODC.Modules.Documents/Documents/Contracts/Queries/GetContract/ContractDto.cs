using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// The card of a contract.
/// </summary>
/// <param name="Terms">The terms, or <see langword="null"/> while nobody filled them in.</param>
/// <param name="State">The state of the contract, if it has terms.</param>
/// <param name="ChangedAt">When the card was changed last: a change of it names this moment.</param>
/// <param name="Closing">How it was closed, if it was.</param>
/// <param name="Changes">The changes since it was completed, the newest first.</param>
/// <param name="Related">The supplementary agreements and acts of the contract the user sees.</param>
/// <param name="Supplements">The completed supplementary agreements the user may carry over to the terms now.</param>
/// <param name="Disagreements">The disagreements on it and their protocols.</param>
/// <param name="CanEdit">Whether the user may change every term.</param>
/// <param name="CanClose">Whether the user may record the end of the contract.</param>
public sealed record ContractDto(
    ContractTermsDto? Terms,
    ContractState? State,
    DateTimeOffset? ChangedAt,
    ContractClosingDto? Closing,
    IReadOnlyList<ContractChangeDto> Changes,
    IReadOnlyList<ContractRelatedDto> Related,
    IReadOnlyList<ContractSupplementDto> Supplements,
    ContractDisagreementsDto Disagreements,
    bool CanEdit,
    bool CanClose);
