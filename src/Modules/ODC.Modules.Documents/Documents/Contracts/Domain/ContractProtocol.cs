using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// A protocol of disagreements of a contract, or one that settles them, as its link and its document tell.
/// </summary>
/// <param name="ContractId">The contract's document.</param>
/// <param name="DocumentId">The protocol.</param>
/// <param name="RegistrationNumber">Its number.</param>
/// <param name="Title">Its title as the user sees it.</param>
/// <param name="Kind">What it is to the contract.</param>
/// <param name="LinkedAt">When it was linked to the contract.</param>
/// <param name="Status">Its state.</param>
/// <param name="ArchivedFrom">The state it had before the archive.</param>
/// <param name="EndedAt">When its route ended, with a refusal too.</param>
public sealed record ContractProtocol(
    Guid ContractId,
    Guid DocumentId,
    string? RegistrationNumber,
    string Title,
    DocumentLinkKind Kind,
    DateTimeOffset LinkedAt,
    DocumentStatus Status,
    DocumentStatus? ArchivedFrom,
    DateTimeOffset? EndedAt)
{
    /// <summary>
    /// Gets a value indicating whether all its parties signed or approved it, an archived one too.
    /// </summary>
    public bool IsCompleted => (ArchivedFrom ?? Status) is DocumentStatus.Signed or DocumentStatus.Approved;

    /// <summary>
    /// Gets a value indicating whether it is still being prepared, considered or corrected.
    /// </summary>
    public bool IsOpen => Status is DocumentStatus.Draft or DocumentStatus.InSigning or DocumentStatus.Rejected;

    /// <summary>
    /// Gets when it began to count for the contract as completed; an imported one was completed before it was linked.
    /// </summary>
    public DateTimeOffset SettlesAt => EndedAt is { } ended && ended > LinkedAt ? ended : LinkedAt;
}
