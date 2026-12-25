namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What the keepers of a contract are reminded of.
/// </summary>
public enum ContractReminder
{
    /// <summary>The term ends soon.</summary>
    Expiring = 0,

    /// <summary>It is the last day to refuse the automatic prolongation.</summary>
    NoticeDeadline = 1,

    /// <summary>The term is over.</summary>
    Expired = 2,
}
