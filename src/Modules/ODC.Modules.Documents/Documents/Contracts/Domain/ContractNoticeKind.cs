namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// What the keepers of a contract were reminded of.
/// </summary>
public enum ContractNoticeKind
{
    /// <summary>The term ends in some days.</summary>
    Expiring = 0,

    /// <summary>The last day to refuse the automatic prolongation comes in some days, or it is today or was missed.</summary>
    NoticeDeadline = 1,

    /// <summary>The term is over.</summary>
    Expired = 2,
}
